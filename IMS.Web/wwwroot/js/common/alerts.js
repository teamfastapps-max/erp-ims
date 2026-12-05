/*!
 * IMS Generic Alert & Confirmation System
 * Single reusable alert helper for success (3s), warning (5s), error (persistent),
 * info (4s), warning confirmation dialogs, field-level errors, and global AJAX/HTTP error mapping.
 */
(function (window, $) {
    "use strict";

    var CONFIG = {
        success: { title: "Success", icon: "fa-solid fa-circle-check", duration: 3000 },
        warning: { title: "Warning", icon: "fa-solid fa-triangle-exclamation", duration: 5000 },
        error:   { title: "Error",   icon: "fa-solid fa-circle-xmark", duration: 0 },
        info:    { title: "Info",    icon: "fa-solid fa-circle-info", duration: 4000 }
    };

    var DEFAULT_MESSAGES = {
        created:    function (e) { return (e || "Record") + " created successfully."; },
        updated:    function (e) { return (e || "Record") + " updated successfully."; },
        deleted:    function (e) { return (e || "Record") + " deleted successfully."; },
        activated:  function (e) { return (e || "Record") + " activated successfully."; },
        deactivated:function (e) { return (e || "Record") + " deactivated successfully."; },
        failed:     "Something went wrong. Please try again.",
        validation: "Please correct the highlighted fields.",
        duplicate:  function (e) { return (e || "Record") + " already exists."; },
        inUse:      function (e) { return "This " + String(e || "record").toLowerCase() + " is in use and cannot be deleted."; },
        forbidden:  "You do not have permission to perform this action.",
        notFound:   "The requested record could not be found.",
        session:    "Your session has expired. Please log in again.",
        network:    "Network connection error. Please check your internet connection and try again."
    };

    function getRegion() {
        var el = document.getElementById("imsGlobalAlertRegion");
        if (!el) {
            el = document.createElement("div");
            el.id = "imsGlobalAlertRegion";
            el.className = "ims-alert-region";
            el.setAttribute("aria-live", "polite");
            el.setAttribute("aria-atomic", "false");
            document.body.appendChild(el);
        }
        return el;
    }

    function escapeHtml(str) {
        return String(str == null ? "" : str)
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;")
            .replace(/'/g, "&#39;");
    }

    function sanitizeMessage(msg, fallback) {
        if (!msg || typeof msg !== "string") return fallback || DEFAULT_MESSAGES.failed;
        var trimmed = msg.trim();
        // Prevent raw SQL errors or .NET stack traces from reaching the UI
        if (/System\.\w+Exception|at\s+[A-Za-z0-9_.]+\(|SqlException|REFERENCE constraint|Violation of (UNIQUE|PRIMARY) KEY/i.test(trimmed)) {
            if (/REFERENCE constraint/i.test(trimmed)) return DEFAULT_MESSAGES.inUse("record");
            if (/UNIQUE KEY|duplicate/i.test(trimmed)) return DEFAULT_MESSAGES.duplicate("Record");
            return fallback || DEFAULT_MESSAGES.failed;
        }
        return trimmed;
    }

    function dismissCard(card) {
        if (!card || card.dataset.closing === "1") return;
        card.dataset.closing = "1";
        card.classList.add("ims-alert-closing");
        setTimeout(function () {
            if (card.parentNode) card.parentNode.removeChild(card);
        }, 180);
    }

    function notify(type, message, title) {
        var spec = CONFIG[type] || CONFIG.info;
        var region = getRegion();
        var cleanMsg = sanitizeMessage(message, spec.title === "Error" ? DEFAULT_MESSAGES.failed : "");
        if (!cleanMsg) return null;

        var card = document.createElement("div");
        card.className = "ims-alert-card ims-alert-" + (CONFIG[type] ? type : "info");
        card.setAttribute("role", type === "error" || type === "warning" ? "alert" : "status");
        card.setAttribute("tabindex", "0");

        card.innerHTML =
            '<div class="ims-alert-icon"><i class="' + spec.icon + '" aria-hidden="true"></i></div>' +
            '<div class="ims-alert-body">' +
                '<div class="ims-alert-title">' + escapeHtml(title || spec.title) + '</div>' +
                '<div class="ims-alert-msg">' + escapeHtml(cleanMsg) + '</div>' +
            '</div>' +
            '<button type="button" class="ims-alert-close" aria-label="Close notification">' +
                '<i class="fa-solid fa-xmark" aria-hidden="true"></i>' +
            '</button>';

        var closeBtn = card.querySelector(".ims-alert-close");
        closeBtn.addEventListener("click", function () { dismissCard(card); });
        card.addEventListener("keydown", function (e) {
            if (e.key === "Escape") dismissCard(card);
        });

        region.appendChild(card);

        var timerId = null;
        if (spec.duration > 0) {
            var remaining = spec.duration;
            var start = Date.now();
            timerId = setTimeout(function () { dismissCard(card); }, remaining);

            card.addEventListener("mouseenter", function () {
                if (timerId) {
                    clearTimeout(timerId);
                    remaining -= (Date.now() - start);
                }
            });
            card.addEventListener("mouseleave", function () {
                if (card.dataset.closing !== "1" && remaining > 0) {
                    start = Date.now();
                    timerId = setTimeout(function () { dismissCard(card); }, remaining);
                }
            });
        }

        return card;
    }

    function showConfirm(message, optionsOrCallback, maybeCallback) {
        var opts = {};
        if (typeof optionsOrCallback === "function") {
            opts = { onConfirm: optionsOrCallback };
        } else {
            opts = $.extend({}, optionsOrCallback || {});
            if (typeof maybeCallback === "function") opts.onConfirm = maybeCallback;
        }

        opts.type = opts.type || "warning";
        opts.title = opts.title || "Confirm Delete";
        opts.confirmText = opts.confirmText || "Yes, Delete";
        opts.cancelText = opts.cancelText || "Cancel";
        opts.message = message || "Are you sure you want to proceed? This action cannot be undone.";

        if (window.IMSConfirm && typeof window.IMSConfirm.show === "function") {
            return window.IMSConfirm.show(opts);
        }

        var confirmed = window.confirm(opts.message);
        if (confirmed && typeof opts.onConfirm === "function") {
            opts.onConfirm(function () {});
        }
        return Promise.resolve(confirmed);
    }

    function showFieldErrors(formSelector, errors) {
        if (!errors || typeof errors !== "object" || !$) return;
        var $container = formSelector ? $(formSelector) : $(document);
        var firstEl = null;

        Object.keys(errors).forEach(function (key) {
            var cleanKey = String(key).replace(/^model\.|^Values\./i, "");
            var msg = errors[key];
            if (!msg) return;

            var $input = $container.find("[data-column='" + cleanKey + "'], [name='" + cleanKey + "'], #" + cleanKey + ", #field_" + cleanKey);
            if ($input.length) {
                $input.addClass("is-invalid");
                if (!firstEl) firstEl = $input.first();

                var $errBox = $container.find("#error_" + cleanKey + ", .field-error[data-for='" + cleanKey + "']");
                if ($errBox.length) {
                    $errBox.text(msg).removeClass("d-none");
                } else {
                    $input.after('<div class="invalid-feedback d-block dynamic-field-error">' + escapeHtml(msg) + '</div>');
                }
            }
        });

        if (firstEl) firstEl.trigger("focus");
    }

    function clearFieldErrors(formSelector) {
        if (!$) return;
        var $container = formSelector ? $(formSelector) : $(document);
        $container.find(".is-invalid").removeClass("is-invalid");
        $container.find(".field-error").text("");
        $container.find(".dynamic-field-error").remove();
    }

    function handleResponse(res, fallbackSuccessMsg, formSelector) {
        if (!res) {
            notify("error", DEFAULT_MESSAGES.failed);
            return false;
        }
        var status = res.status || (res.success === true ? "success" : "error");
        if (status === "success") {
            notify("success", res.message || fallbackSuccessMsg || "Completed successfully.");
            return true;
        }
        if (res.errors && Object.keys(res.errors).length > 0 && formSelector) {
            showFieldErrors(formSelector, res.errors);
        }
        if (status === "warning") {
            notify("warning", res.message || DEFAULT_MESSAGES.validation);
            return false;
        }
        notify("error", res.message || DEFAULT_MESSAGES.failed);
        return false;
    }

    function mapHttpError(xhr) {
        if (!xhr) return { status: "error", message: DEFAULT_MESSAGES.failed };
        var body = xhr.responseJSON;
        if (!body && xhr.responseText && xhr.responseText.trim().charAt(0) === "{") {
            try { body = JSON.parse(xhr.responseText); } catch (e) { }
        }

        if (xhr.status === 0) return { status: "error", message: DEFAULT_MESSAGES.network };
        if (xhr.status === 401) return { status: "error", message: (body && body.message) || DEFAULT_MESSAGES.session };
        if (xhr.status === 403) return { status: "warning", message: (body && body.message) || DEFAULT_MESSAGES.forbidden };
        if (xhr.status === 404) return { status: "warning", message: (body && body.message) || DEFAULT_MESSAGES.notFound };
        if (xhr.status === 409 || xhr.status === 422) {
            return {
                status: (body && body.status) || "warning",
                message: (body && body.message) || DEFAULT_MESSAGES.validation,
                errors: (body && body.errors) || {}
            };
        }
        if (xhr.status >= 500) {
            return { status: "error", message: DEFAULT_MESSAGES.failed };
        }
        return {
            status: (body && body.status) || "error",
            message: sanitizeMessage((body && body.message) || "", DEFAULT_MESSAGES.failed),
            errors: (body && body.errors) || {}
        };
    }

    function handleAjaxError(xhr, formSelector) {
        if (xhr) xhr._imsAlertHandled = true;
        var mapped = mapHttpError(xhr);
        if (mapped.errors && Object.keys(mapped.errors).length > 0 && formSelector) {
            showFieldErrors(formSelector, mapped.errors);
        }
        notify(mapped.status, mapped.message);
        return mapped;
    }

    // Global safety net for unhandled jQuery AJAX failures (network / 401 / 403 / 404 / 422 / 500)
    if ($) {
        $(document).ajaxError(function (_event, jqXHR, settings) {
            if (!jqXHR || jqXHR._imsAlertHandled || jqXHR.statusText === "abort") return;
            if (settings && settings.suppressGlobalAlert) return;
            var mapped = mapHttpError(jqXHR);
            notify(mapped.status, mapped.message);
        });
    }

    // Escape key closes the newest visible alert
    document.addEventListener("keydown", function (e) {
        if (e.key !== "Escape") return;
        var region = document.getElementById("imsGlobalAlertRegion");
        if (!region || !region.lastElementChild) return;
        dismissCard(region.lastElementChild);
    });

    var api = {
        success: function (msg, title) { return notify("success", msg, title); },
        warning: function (msg, title) { return notify("warning", msg, title); },
        error:   function (msg, title) { return notify("error", msg, title); },
        info:    function (msg, title) { return notify("info", msg, title); },
        confirm: showConfirm,
        messages: DEFAULT_MESSAGES,
        handleResponse: handleResponse,
        handleAjaxError: handleAjaxError,
        showFieldErrors: showFieldErrors,
        clearFieldErrors: clearFieldErrors,
        fromFlash: function (flash) {
            if (!flash || !flash.message) return;
            notify(flash.status || "info", flash.message, flash.title);
        }
    };

    window.IMSAlert = api;
    window.alertSystem = api;
})(window, window.jQuery);
