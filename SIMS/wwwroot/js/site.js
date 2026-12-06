
// ======================================================
// SIMS - Shared Client-Side JavaScript
// Task 4.4 - Member 4
// ======================================================

(function () {
    "use strict";

    const submittingForms = new WeakSet();

    // ==================================================
    // 1. Prevent Double Submit
    // 2. Display Loading Spinner
    // ==================================================

    document.addEventListener("submit", function (event) {

        const form = event.target;

        if (!(form instanceof HTMLFormElement)) {
            return;
        }

        // Respect other validation scripts.
        if (event.defaultPrevented) {
            return;
        }

        // Only apply to POST forms.
        if (form.method.toLowerCase() !== "post") {
            return;
        }

        // Allow individual forms to opt out.
        if (form.hasAttribute("data-no-submit-lock")) {
            return;
        }

        // Prevent repeated submissions.
        if (submittingForms.has(form)) {
            event.preventDefault();
            return;
        }

        // Check native HTML validation.
        if (!form.noValidate &&
            !event.submitter?.formNoValidate &&
            !form.checkValidity()) {
            return;
        }

        // Respect jQuery unobtrusive validation.
        if (window.jQuery) {
            const validator = window.jQuery(form).data("validator");

            if (validator && !validator.form()) {
                event.preventDefault();
                return;
            }
        }

        submittingForms.add(form);

        const submitButton = event.submitter ||
            form.querySelector(
                'button[type="submit"], input[type="submit"]'
            );

        if (!submitButton) {
            return;
        }

        // Delay disabling until form data has been collected.
        window.setTimeout(function () {

            if (event.defaultPrevented) {
                submittingForms.delete(form);
                return;
            }

            submitButton.dataset.simsSubmitLocked = "true";

            if (submitButton.tagName === "BUTTON") {

                submitButton.dataset.originalHtml =
                    submitButton.innerHTML;

                submitButton.innerHTML =
                    '<span class="spinner-border spinner-border-sm me-2" ' +
                    'role="status" aria-hidden="true"></span>' +
                    'Processing...';

            } else {

                submitButton.dataset.originalValue =
                    submitButton.value;

                submitButton.value = "Processing...";
            }

            submitButton.disabled = true;

            submitButton.setAttribute("aria-busy", "true");

        }, 0);

    });

    // Restore buttons when returning through browser history.
    window.addEventListener("pageshow", function () {

        document.querySelectorAll(
            '[data-sims-submit-locked="true"]'
        ).forEach(function (button) {

            if (button.dataset.originalHtml !== undefined) {
                button.innerHTML = button.dataset.originalHtml;
            }

            if (button.dataset.originalValue !== undefined) {
                button.value = button.dataset.originalValue;
            }

            button.disabled = false;
            button.removeAttribute("aria-busy");

            delete button.dataset.simsSubmitLocked;
            delete button.dataset.originalHtml;
            delete button.dataset.originalValue;
        });

        document.querySelectorAll("form").forEach(function (form) {
            submittingForms.delete(form);
        });

    });

    // ==================================================
    // 3. Automatically Dismiss Alerts After 5 Seconds
    // ==================================================

    function initializeAlerts() {

        const alerts = document.querySelectorAll(
            ".alert-success, [data-auto-dismiss]"
        );

        alerts.forEach(function (alert) {

            // Keep persistent security and validation messages.
            if (alert.hasAttribute("data-persistent")) {
                return;
            }

            if (alert.closest(".modal")) {
                return;
            }

            window.setTimeout(function () {

                if (!alert.isConnected) {
                    return;
                }

                if (window.bootstrap && window.bootstrap.Alert) {

                    const instance =
                        window.bootstrap.Alert.getOrCreateInstance(alert);

                    instance.close();

                } else {

                    alert.remove();
                }

            }, 5000);

        });
    }

    // ==================================================
    // 4. Keyboard Shortcut: Press "/" to Focus Search
    // ==================================================

    document.addEventListener("keydown", function (event) {

        if (event.key !== "/" ||
            event.ctrlKey ||
            event.altKey ||
            event.metaKey ||
            event.shiftKey ||
            event.defaultPrevented ||
            event.isComposing) {
            return;
        }

        const target = event.target;

        // Do not interrupt users while typing.
        if (target instanceof Element &&
            (target.closest("input, textarea, select") ||
             target.isContentEditable)) {
            return;
        }

        // Do not interrupt an active modal.
        if (document.querySelector(".modal.show")) {
            return;
        }

        const searchInputs = document.querySelectorAll(
            'input[type="search"], ' +
            'input[name="search"], ' +
            'input[data-search-shortcut]'
        );

        const searchInput = Array.from(searchInputs).find(
            function (input) {

                return !input.disabled &&
                    !input.readOnly &&
                    input.getClientRects().length > 0;
            }
        );

        if (searchInput) {

            event.preventDefault();

            searchInput.focus();
            searchInput.select();
        }

    });

    // ==================================================
    // 5. Reset Create Modals on Close (Preserve Edit Modals)
    // ==================================================

    document.addEventListener("hidden.bs.modal", function (event) {

        const modal = event.target;
        if (!(modal instanceof Element)) {
            return;
        }

        // Skip Edit / Confirmation modals that populate fields dynamically
        if (modal.hasAttribute("data-no-reset") ||
            /^edit|^archive|^delete/i.test(modal.id || "")) {
            return;
        }

        modal.querySelectorAll("form").forEach(function (form) {
            form.reset();
            form.classList.remove("was-validated");
            form.querySelectorAll(".is-invalid, .is-valid, .input-validation-error").forEach(function (el) {
                el.classList.remove("is-invalid", "is-valid", "input-validation-error");
            });
            form.querySelectorAll(".field-validation-error").forEach(function (el) {
                el.textContent = "";
                el.classList.remove("field-validation-error");
                el.classList.add("field-validation-valid");
            });
        });

    });

    // Initialize shared UI behavior.
    if (document.readyState === "loading") {

        document.addEventListener(
            "DOMContentLoaded",
            initializeAlerts
        );

    } else {

        initializeAlerts();
    }

})();
