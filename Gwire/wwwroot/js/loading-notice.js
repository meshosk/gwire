window.gwire = window.gwire || {};

(() => {
    /** Bootstrap modal of the LoadingNotice component; it cannot be closed by the user. */
    class LoadingNotice {
        constructor(element) {
            this.element = element;
            this.previousFocus = document.activeElement;
            this.modal = bootstrap.Modal.getOrCreateInstance(element, { backdrop: "static", keyboard: false });
            // Leaving the page removes the element, but not the backdrop.
            this.removalObserver = new MutationObserver(() => {
                if (!element.isConnected) {
                    window.gwire.hideLoadingNotice(element);
                }
            });
        }

        show() {
            this.modal.show();
            this.removalObserver.observe(document.body, { childList: true, subtree: true });
        }

        hide() {
            this.removalObserver.disconnect();
            this.modal.hide();
            this.modal.dispose();
            if (this.previousFocus?.isConnected) {
                this.previousFocus.focus({ preventScroll: true });
            }
        }
    }

    window.gwire.showLoadingNotice = element => {
        element.gwireLoadingNotice = new LoadingNotice(element);
        element.gwireLoadingNotice.show();
    };

    window.gwire.hideLoadingNotice = element => {
        const notice = element?.gwireLoadingNotice;
        if (notice) {
            delete element.gwireLoadingNotice;
            notice.hide();
        }
    };
})();
