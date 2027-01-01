window.gwire = window.gwire || {};

(() => {
    /**
     * Passes the pointer and keys of cable mode to .NET, which draws the cable. Pan mode has priority.
     * Outside cable mode passes only the pointer over a cable, for the preview of a bend point.
     */
    class CableDrawing {
        /** Pointer that drags a bend point; .NET starts the drag on pointerdown. */
        dragPointerId = null;
        /** Whether the pointer is over a cable outside cable mode. */
        hovering = false;

        constructor(editor, receiver) {
            this.editor = editor;
            this.receiver = receiver;
            this.svg = editor.querySelector(".scheme-editor-canvas");
            this.controller = new AbortController();

            const options = { signal: this.controller.signal };
            // Intercept the pointer before the editor's part-selection and drag handlers.
            const captureOptions = { ...options, capture: true };
            this.svg.addEventListener("pointerdown", this.handlePointerDown, captureOptions);
            this.svg.addEventListener("pointermove", this.handlePointerMove, captureOptions);
            this.svg.addEventListener("pointerup", this.handlePointerUp, captureOptions);
            this.svg.addEventListener("pointercancel", this.cancelDrag, captureOptions);
            this.svg.addEventListener("lostpointercapture", this.cancelDrag, captureOptions);
            this.svg.addEventListener("click", this.handleClick, captureOptions);
            this.svg.addEventListener("contextmenu", this.handleContextMenu, captureOptions);
            this.svg.addEventListener("pointerleave", this.handlePointerLeave, options);
            window.addEventListener("keydown", this.handleKeyDown, options);
        }

        /** Whether the event belongs to cable mode: not while panning, and not in a menu or popup inside the canvas. */
        handles(event) {
            const pan = this.editor.gwireSchemePan;
            return pan && this.svg.closest(".cable-mode") && !pan.isPanMode() && pan.pointerId === null &&
                !event.target.closest("foreignObject");
        }

        send(method, event) {
            const position = new DOMPoint(event.clientX, event.clientY).matrixTransform(this.svg.getScreenCTM().inverse());
            return this.receiver.invokeMethod(method, position.x, position.y);
        }

        // Arrow-function handlers retain this instance when called by DOM events.
        handlePointerDown = (event) => {
            if (!this.handles(event) || event.button !== 0) {
                return;
            }
            event.preventDefault();
            event.stopImmediatePropagation();
            this.editor.focus({ preventScroll: true });
            // Ctrl+click is a right click on macOS.
            if (event.isPrimary && !event.ctrlKey && this.send("Click", event)) {
                this.dragPointerId = event.pointerId;
                // Continue receiving the drag even when the pointer leaves the canvas.
                this.svg.setPointerCapture(event.pointerId);
            }
        };

        // A started drag goes on even if a pan key is pressed meanwhile.
        handlePointerMove = (event) => {
            if (event.pointerId === this.dragPointerId || (this.handles(event) && event.isPrimary)) {
                this.hovering = false;
                this.send("MovePointer", event);
                return;
            }

            const pan = this.editor.gwireSchemePan;
            const hovering = Boolean(pan && !this.svg.closest(".cable-mode") && !pan.isPanMode() && event.buttons === 0 &&
                event.pointerType !== "touch" && event.target.closest(".cable-line"));
            if (hovering) {
                this.send("HoverCable", event);
            } else if (this.hovering) {
                this.receiver.invokeMethod("CancelDrawing");
            }
            this.hovering = hovering;
        };

        handlePointerUp = (event) => {
            if (event.pointerId === this.dragPointerId) {
                this.dragPointerId = null;
                this.send("EndBendDrag", event);
            }
        };

        // After a normal release the drag has already ended, so the lost capture is ignored.
        cancelDrag = (event) => {
            if (event.pointerId === this.dragPointerId) {
                this.dragPointerId = null;
                this.receiver.invokeMethod("CancelDrawing");
            }
        };

        // The cable is placed on pointerdown; the click must not select a part.
        handleClick = (event) => {
            if (this.handles(event)) {
                event.stopImmediatePropagation();
            }
        };

        // A right click cancels the drawn cable or the drag; without one it opens the context menu.
        handleContextMenu = (event) => {
            if (this.receiver.invokeMethod("CancelDrawing")) {
                event.preventDefault();
                event.stopImmediatePropagation();
            }
        };

        // A lifted finger also leaves the canvas, but the next tap finishes the cable.
        handlePointerLeave = (event) => {
            if (event.pointerType !== "touch" && (this.svg.closest(".cable-mode") || this.hovering)) {
                this.hovering = false;
                this.receiver.invokeMethod("CancelDrawing");
            }
        };

        handleKeyDown = (event) => {
            // Leave text input, modified shortcuts, canvas menus, and dialogs to their own handlers.
            if (event.repeat || event.ctrlKey || event.metaKey || event.altKey ||
                event.target.closest("input, textarea, select, [contenteditable], foreignObject") ||
                document.querySelector(".modal.show")) {
                return;
            }
            if (event.key.toLowerCase() === "b") {
                this.receiver.invokeMethodAsync("ToggleRoundedBends");
                return;
            }
            // Escape cancels the drawn cable or the drag first; without one it turns cable mode off.
            if (event.key.toLowerCase() === "c" || (event.key === "Escape" && this.svg.closest(".cable-mode") &&
                !this.receiver.invokeMethod("CancelDrawing"))) {
                this.receiver.invokeMethodAsync("ToggleCableMode");
            }
        };

        detach() {
            this.controller.abort();
        }
    }

    window.gwire.attachCableDrawing = (editor, receiver) => new CableDrawing(editor, receiver);
})();
