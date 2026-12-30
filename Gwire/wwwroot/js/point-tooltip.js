window.gwire = window.gwire || {};

(() => {
    /** Shows the label of the connection point under the pointer in one Bootstrap tooltip for the whole scheme editor. */
    class PointTooltip {
        constructor(element) {
            this.element = element;
            this.shownPoint = null;
            this.tooltip = new bootstrap.Tooltip(element, {
                selector: "[data-point-label]",
                // Read on every show, because the label of a cable end changes with its connection.
                title: (point) => point.dataset.pointLabel,
                trigger: "hover",
                // The pointer must not leave the canvas onto the tooltip; that would cancel a cable being drawn.
                customClass: "pe-none",
                animation: false
            });
            element.addEventListener("show.bs.tooltip", this.rememberPoint);
            element.addEventListener("pointerdown", this.hide, true);
            element.addEventListener("keydown", this.hide, true);
            element.addEventListener("wheel", this.hide, { capture: true, passive: true });
        }

        // Arrow-function handlers retain this instance when called by DOM events.
        rememberPoint = (event) => {
            this.shownPoint = event.target;
        };

        // The tooltip does not follow a moved point and would stay on the screen after its point is deleted.
        hide = () => {
            if (this.shownPoint) {
                bootstrap.Tooltip.getInstance(this.shownPoint)?.hide();
                this.shownPoint = null;
            }
        };

        dispose() {
            this.hide();
            this.tooltip.dispose();
            this.element.removeEventListener("show.bs.tooltip", this.rememberPoint);
            this.element.removeEventListener("pointerdown", this.hide, true);
            this.element.removeEventListener("keydown", this.hide, true);
            this.element.removeEventListener("wheel", this.hide, true);
        }
    }

    window.gwire.enablePointTooltip = (element) => {
        element.gwirePointTooltip = new PointTooltip(element);
    };

    window.gwire.disablePointTooltip = (element) => {
        if (element?.gwirePointTooltip) {
            element.gwirePointTooltip.dispose();
            delete element.gwirePointTooltip;
        }
    };
})();
