(function () {
    "use strict";

    const rabbent = window.rabbent || {};

    rabbent.focusElement = function (selector) {
        const element = document.querySelector(selector);
        if (element && typeof element.focus === "function") {
            element.focus();
            return true;
        }

        return false;
    };

    rabbent.scrollToTop = function () {
        window.scrollTo({ top: 0, behavior: "smooth" });
    };

    rabbent.setBodyScrollLocked = function (locked) {
        document.body.classList.toggle("rb-scroll-locked", Boolean(locked));
    };

    // datetime-local values carry no time zone, so they are converted here, in the customer's own zone.
    rabbent.localInputToUtc = function (value) {
        const date = value ? new Date(value) : null;
        return date && !isNaN(date.getTime()) ? date.toISOString() : null;
    };

    rabbent.utcToLocalInput = function (value) {
        const date = value ? new Date(value) : null;
        if (!date || isNaN(date.getTime())) return null;
        return new Date(date.getTime() - date.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
    };

    // Local previews of the files just chosen in a file input; nothing is uploaded here.
    rabbent.previewFiles = function (inputId) {
        const input = document.getElementById(inputId);
        return input ? Array.from(input.files, function (file) { return URL.createObjectURL(file); }) : [];
    };

    rabbent.openReceipt = function (base64, contentType, fileName, preview) {
        const binary = atob(base64);
        const bytes = new Uint8Array(binary.length);
        for (let i = 0; i < binary.length; i += 1) {
            bytes[i] = binary.charCodeAt(i);
        }

        const url = URL.createObjectURL(new Blob([bytes], { type: contentType || "application/octet-stream" }));
        const name = fileName || "payment-receipt";

        if (preview) {
            window.open(url, "_blank", "noopener,noreferrer");
        } else {
            const link = document.createElement("a");
            link.href = url;
            link.download = name;
            document.body.appendChild(link);
            link.click();
            link.remove();
        }

        window.setTimeout(function () { URL.revokeObjectURL(url); }, 30000);
    };

    document.addEventListener("click", function (event) {
        const toggle = event.target.closest("[data-rb-password-toggle]");
        if (!toggle) {
            return;
        }

        const input = document.getElementById(toggle.getAttribute("data-rb-password-toggle"));
        if (!input) {
            return;
        }

        const showPassword = input.type === "password";
        input.type = showPassword ? "text" : "password";
        toggle.textContent = showPassword ? "Hide password" : "Show password";
        toggle.setAttribute("aria-pressed", showPassword ? "true" : "false");
    });

    window.rabbent = rabbent;
})();
