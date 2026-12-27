window.gwire = window.gwire || {};

window.gwire.enablePointerCapture = (element) => {
    element.setAttribute("data-pointer-capture", "");
    element.addEventListener("pointerdown", (event) => {
        if (event.button === 0 && event.isPrimary &&
            event.target.closest("[data-pointer-capture]") === element) {
            element.setPointerCapture(event.pointerId);
        }
    });
};
