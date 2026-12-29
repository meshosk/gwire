window.gwire = window.gwire || {};

(() => {
    /** Owns the viewport, pan mode, and event subscriptions for one scheme editor. */
    class SchemePan {
        static minZoom = 0.2;
        static maxZoom = 2;
        /** Wheel zoom is reported to .NET only after the wheel has been still this long (ms). */
        static wheelReportDelay = 150;
        /** Holding any of these keys temporarily inverts the pan mode. */
        static panKeys = ["Space", "ShiftLeft", "ShiftRight"];

        zoom = 1;
        panEnabled = false;
        panKeyHeld = false;
        pointerId = null;
        lastX = 0;
        lastY = 0;
        x = 0;
        y = 0;
        suppressClick = false;
        /** Timer of a wheel zoom not yet reported to .NET. */
        wheelReportTimer = null;
        /** The viewport before the current wheel gesture; restored if .NET rejects its zoom. */
        viewBeforeWheel = null;

        constructor(editor, receiver, state) {
            this.zoom = state.zoom;
            this.x = state.x;
            this.y = state.y;
            this.panEnabled = state.panEnabled;
            this.editor = editor;
            this.receiver = receiver;
            this.svg = editor.querySelector(".scheme-editor-canvas");
            this.toggle = document.getElementById("scheme-pan-toggle");
            this.icon = this.toggle.querySelector("i");
            this.grid = this.svg.querySelector('rect[fill="url(#scheme-grid)"]');
            this.controller = new AbortController();

            const options = { signal: this.controller.signal };
            // Intercept pan gestures before the editor's part-selection and drag handlers.
            const captureOptions = { ...options, capture: true };
            this.toggle.addEventListener("click", this.toggleMode, options);
            window.addEventListener("keydown", this.handleKeyDown, options);
            window.addEventListener("keyup", this.handleKeyUp, options);
            window.addEventListener("blur", this.releasePanKey, options);
            this.svg.addEventListener("pointerdown", this.startPan, captureOptions);
            this.svg.addEventListener("pointermove", this.movePan, captureOptions);
            this.svg.addEventListener("pointerup", this.endPan, captureOptions);
            this.svg.addEventListener("pointercancel", this.endPan, captureOptions);
            this.svg.addEventListener("lostpointercapture", this.endPan, captureOptions);
            this.svg.addEventListener("click", this.handleClick, captureOptions);
            this.svg.addEventListener("wheel", this.handleWheel, { ...options, passive: false });

            // At 100%, one scheme unit equals one CSS pixel, including after resizing.
            this.svg.setAttribute("preserveAspectRatio", "none");
            this.resizeObserver = new ResizeObserver(() => this.updateView());
            this.resizeObserver.observe(this.svg);
            // Blazor may remove the editor before .NET disposal can resolve its element reference.
            this.removalObserver = new MutationObserver(() => {
                if (!editor.isConnected) {
                    window.gwire.disableSchemePan(editor);
                }
            });
            this.removalObserver.observe(document.body, { childList: true, subtree: true });
            this.updateView();
            this.updateMode();
        }

        // Arrow-function handlers retain this instance when called by DOM events.
        toggleMode = () => {
            if (!this.panKeyHeld) {
                this.panEnabled = !this.panEnabled;
                this.saveViewport();
                this.updateMode();
            }
        };

        /** A held pan key temporarily inverts the mode chosen with the toolbar button. */
        isPanMode() {
            return this.panEnabled !== this.panKeyHeld;
        }

        updateMode() {
            const panning = this.isPanMode();
            this.svg.classList.toggle("pan-ready", panning);
            this.svg.classList.toggle("panning", panning && this.pointerId !== null);
            this.toggle.classList.toggle("active", panning);
            this.toggle.disabled = this.panKeyHeld;
            this.toggle.setAttribute("aria-pressed", String(panning));
            this.toggle.title = panning ? "Pan mode (hold Shift or Space to edit)" : "Edit mode (hold Shift or Space to pan)";
            this.icon.classList.toggle("fa-computer-mouse", !panning);
            this.icon.classList.toggle("fa-up-down-left-right", panning);
        }

        handleKeyDown = (event) => {
            // Leave text input, modified shortcuts, and unrelated controls to their own handlers.
            if (!SchemePan.panKeys.includes(event.code) || event.ctrlKey || event.metaKey || event.altKey ||
                event.target.closest("input, textarea, select, [contenteditable]") ||
                (event.target.closest("button, a") && event.target.closest("#scheme-pan-toggle") !== this.toggle &&
                 !this.svg.matches(":hover"))) {
                return;
            }
            if (this.editor.contains(document.activeElement) || this.svg.matches(":hover")) {
                event.preventDefault();
            }
            this.panKeyHeld = true;
            this.updateMode();
        };

        handleKeyUp = (event) => {
            if (SchemePan.panKeys.includes(event.code)) {
                this.releasePanKey();
            }
        };

        // Also reset on window blur, since the corresponding keyup may happen elsewhere.
        releasePanKey = () => {
            this.panKeyHeld = false;
            this.updateMode();
        };

        saveViewport() {
            this.receiver.invokeMethod("HandleViewportChanged", this.x, this.y, this.panEnabled);
        }

        /** Move the viewport and grid together so the background covers the visible area. */
        updateView() {
            const width = this.svg.clientWidth / this.zoom;
            const height = this.svg.clientHeight / this.zoom;
            this.svg.setAttribute("viewBox", `${this.x} ${this.y} ${width} ${height}`);
            this.grid.setAttribute("x", this.x);
            this.grid.setAttribute("y", this.y);
        }

        /**
         * Zoom around the cursor, keeping its scheme position fixed on screen. Only the viewBox changes while
         * the wheel turns; .NET gets the final zoom once the wheel is still (see reportWheelZoom), so the
         * scheme is not re-rendered on every wheel step.
         */
        handleWheel = (event) => {
            event.preventDefault();
            // A pressed button means a pan or a part/cable drag; .NET converts that drag with the current zoom.
            if (this.pointerId !== null || event.buttons !== 0) {
                return;
            }
            // Wheel deltas can be expressed in pixels, lines, or pages.
            const deltaUnit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? this.svg.clientHeight : 1;
            const zoom = this.clampZoom(this.zoom * Math.exp(-event.deltaY * deltaUnit * 0.001));
            if (zoom === this.zoom) {
                return;
            }
            if (this.wheelReportTimer === null) {
                this.viewBeforeWheel = { x: this.x, y: this.y, zoom: this.zoom };
            }
            const bounds = this.svg.getBoundingClientRect();
            this.applyZoom(zoom, event.clientX - bounds.left, event.clientY - bounds.top);
            clearTimeout(this.wheelReportTimer);
            this.wheelReportTimer = setTimeout(this.reportWheelZoom, SchemePan.wheelReportDelay);
        };

        /**
         * Sends a pending wheel zoom to .NET. Also called on pointerdown, before the renderers start a drag,
         * so .NET never converts a drag with an old zoom. If .NET rejects it (history frozen), the viewport goes back.
         */
        reportWheelZoom = () => {
            if (this.wheelReportTimer === null) {
                return;
            }
            clearTimeout(this.wheelReportTimer);
            this.wheelReportTimer = null;
            if (!this.receiver.invokeMethod("HandleZoomChanged", this.zoom)) {
                ({ x: this.x, y: this.y, zoom: this.zoom } = this.viewBeforeWheel);
                this.updateView();
            }
            this.saveViewport();
        };

        /** Center of the visible part of the canvas in scheme units. */
        getCenter() {
            return {
                x: this.x + this.svg.clientWidth / this.zoom / 2,
                y: this.y + this.svg.clientHeight / this.zoom / 2
            };
        }

        clampZoom(zoom) {
            return Math.min(SchemePan.maxZoom, Math.max(SchemePan.minZoom, zoom));
        }

        applyZoom(zoom, cursorX, cursorY) {
            this.x += cursorX / this.zoom - cursorX / zoom;
            this.y += cursorY / this.zoom - cursorY / zoom;
            this.zoom = zoom;
            this.updateView();
        }

        /** Toolbar zoom around the viewport center, reported to .NET at once. */
        setZoom(zoom) {
            this.reportWheelZoom();
            zoom = this.clampZoom(zoom);
            if (this.pointerId !== null || zoom === this.zoom) {
                return;
            }

            // WebAssembly interop is synchronous so C# receives the scale before the next drag.
            // The editor rejects zoom changes while a part or cable point is being dragged.
            if (!this.receiver.invokeMethod("HandleZoomChanged", zoom)) {
                return;
            }

            this.applyZoom(zoom, this.svg.clientWidth / 2, this.svg.clientHeight / 2);
            this.saveViewport();
        }

        /**
         * Zooms and centers the viewport so the whole scheme (parts and cables) is visible, then reports the zoom
         * to .NET. Waits one frame so Blazor has rendered a scheme that was just loaded.
         */
        async fitContent() {
            await new Promise(resolve => requestAnimationFrame(resolve));
            const content = this.svg.querySelector("[data-pdf-content]");
            if (!content?.children.length) {
                return;
            }
            const padding = 20;
            const bounds = content.getBBox();
            const width = bounds.width + padding * 2;
            const height = bounds.height + padding * 2;
            if (![bounds.x, bounds.y, width, height].every(Number.isFinite) || width <= 0 || height <= 0) {
                return;
            }
            this.reportWheelZoom();
            const zoom = this.clampZoom(Math.min(this.svg.clientWidth / width, this.svg.clientHeight / height));
            if (this.pointerId !== null || !this.receiver.invokeMethod("HandleZoomChanged", zoom)) {
                return;
            }
            this.zoom = zoom;
            this.x = bounds.x + bounds.width / 2 - this.svg.clientWidth / zoom / 2;
            this.y = bounds.y + bounds.height / 2 - this.svg.clientHeight / zoom / 2;
            this.updateView();
            this.saveViewport();
        }

        startPan = (event) => {
            this.reportWheelZoom();
            this.suppressClick = false;
            if (!this.isPanMode() || event.button !== 0 || !event.isPrimary || this.pointerId !== null) {
                return;
            }
            this.pointerId = event.pointerId;
            this.lastX = event.clientX;
            this.lastY = event.clientY;
            this.suppressClick = true;
            this.editor.focus({ preventScroll: true });
            // Continue receiving this gesture even when the pointer leaves the canvas.
            this.svg.setPointerCapture(this.pointerId);
            this.svg.classList.add("panning");
            event.preventDefault();
            event.stopImmediatePropagation();
        };

        movePan = (event) => {
            if (event.pointerId !== this.pointerId) {
                return;
            }
            if (this.isPanMode()) {
                this.x -= (event.clientX - this.lastX) / this.zoom;
                this.y -= (event.clientY - this.lastY) / this.zoom;
                this.updateView();
                this.saveViewport();
            }
            // Track movement while a pan key switches modes to avoid a jump when panning resumes.
            this.lastX = event.clientX;
            this.lastY = event.clientY;
            event.preventDefault();
            event.stopImmediatePropagation();
        };

        endPan = (event) => {
            if (event.pointerId !== this.pointerId) {
                return;
            }
            this.pointerId = null;
            this.svg.classList.remove("panning");
            if (this.svg.hasPointerCapture(event.pointerId)) {
                this.svg.releasePointerCapture(event.pointerId);
            }
            event.stopImmediatePropagation();
        };

        handleClick = (event) => {
            // A completed pan gesture must not trigger a part-selection click.
            if (this.suppressClick) {
                this.suppressClick = false;
                event.preventDefault();
                event.stopImmediatePropagation();
            }
        };

        /** Release subscriptions and pointer capture when Blazor disposes the editor. */
        dispose() {
            try {
                // Keep the last wheel zoom in the editor state for the next visit.
                this.reportWheelZoom();
            } catch {
                // The .NET receiver may already be disposed when the editor is removed.
            }
            this.controller.abort();
            this.resizeObserver.disconnect();
            this.removalObserver.disconnect();
            if (this.pointerId !== null && this.svg.hasPointerCapture(this.pointerId)) {
                this.svg.releasePointerCapture(this.pointerId);
            }
            this.releasePanKey();
        }
    }

    // Blazor entry points share the same viewport controller for wheel and toolbar zoom.
    window.gwire.enableSchemePan = (editor, receiver, state) => {
        editor.gwireSchemePan = new SchemePan(editor, receiver, state);
    };

    window.gwire.setSchemeZoom = (editor, zoom) => {
        editor?.gwireSchemePan?.setZoom(zoom);
    };

    window.gwire.fitSchemeContent = (editor) => editor?.gwireSchemePan?.fitContent();

    window.gwire.getSchemeCenter = (editor) => editor.gwireSchemePan.getCenter();

    window.gwire.disableSchemePan = (editor) => {
        if (!editor) {
            return;
        }
        editor.gwireSchemePan?.dispose();
        delete editor.gwireSchemePan;
    };
})();
