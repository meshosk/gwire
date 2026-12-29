/** Shows a Bootstrap modal and tells .NET when it has fully closed. */
export class ConfirmationModal {
    constructor(element, receiver) {
        this.element = element;
        this.receiver = receiver;
    }

    show() {
        const element = this.element;
        this.modal = bootstrap.Modal.getOrCreateInstance(element);
        this.previousFocus = document.activeElement;
        this.shown = new Promise(resolve => {
            element.addEventListener("shown.bs.modal", resolve, { once: true });
        });
        this.hidden = new Promise(resolve => {
            element.addEventListener("hidden.bs.modal", resolve, { once: true });
        });
        element.gwireConfirmation = this;
        element.addEventListener("hidden.bs.modal", this.handleHidden, { once: true });
        // A modal below takes the focus back when Bootstrap moves it here, so move it again.
        element.addEventListener("shown.bs.modal", () => {
            if (!element.contains(document.activeElement)) {
                element.focus({ preventScroll: true });
            }
        }, { once: true });
        const modalsBelow = document.querySelectorAll(".modal.show").length;
        this.modal.show();
        if (modalsBelow > 0) {
            // Bootstrap puts all modals in one layer above all backdrops, so raise both to darken the modals below too.
            const backdrop = [...document.querySelectorAll(".modal-backdrop")].at(-1);
            backdrop.style.setProperty("--bs-backdrop-zindex", 1050 + modalsBelow * 10);
            element.style.setProperty("--bs-modal-zindex", 1055 + modalsBelow * 10);
        }
    }

    // Arrow-function handler retains this instance when called by DOM events.
    handleHidden = async () => {
        if (this.previousFocus?.isConnected) {
            this.previousFocus.focus({ preventScroll: true });
        }
        await this.receiver.invokeMethodAsync("Complete");
    };

    async hide() {
        await this.shown;
        this.modal.hide();
        await this.hidden;
    }

    async dispose() {
        const element = this.element;
        element.removeEventListener("hidden.bs.modal", this.handleHidden);
        await this.shown;
        if (element.classList.contains("show")) {
            this.modal.hide();
            await this.hidden;
        }
        await this.hidden;
        this.modal.dispose();
        delete element.gwireConfirmation;
    }
}

export function show(element, receiver) {
    new ConfirmationModal(element, receiver).show();
}

export async function hide(element) {
    await element.gwireConfirmation?.hide();
}

export async function dispose(element) {
    await element.gwireConfirmation?.dispose();
}
