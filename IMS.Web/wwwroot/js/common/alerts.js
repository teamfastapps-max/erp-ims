/*!
 * IMS Unified Toast, Alert & Confirm Dialog System
 * Single common helper for:
 *  - Toast notifications (#toast-container)
 *  - Alert & Confirm dialogs (<dialog class="ims-dialog">)
 *  - Field-level validation errors & global AJAX/HTTP error mapping
 *  - window.IMSAlert, window.alertSystem, window.IMSConfirm, and window.toastr shim
 */
(function (window, $) {
    "use strict";

    var TOAST_SPEC = {
        success: { title: "Saved",   duration: 4000 },
        error:   { title: "Error",   duration: 5000 },
        warning: { title: "Warning", duration: 5000 },
        info:    { title: "Info",    duration: 4000 }
    };

    var DIALOG_KINDS = {
        "delete":     { c: "var(--ims-err)",  t: "var(--ims-err-bg)",  icon: "!", cls: "danger",  defaultTitle: "Delete record?",    defaultYes: "Delete",     defaultNo: "Cancel" },
        "danger":     { c: "var(--ims-err)",  t: "var(--ims-err-bg)",  icon: "!", cls: "danger",  defaultTitle: "Confirm action",    defaultYes: "Confirm",    defaultNo: "Cancel" },
        "deactivate": { c: "var(--ims-warn)", t: "var(--ims-warn-bg)", icon: "!", cls: "primary", defaultTitle: "Confirm change",    defaultYes: "Deactivate", defaultNo: "Cancel" },
        "warning":    { c: "var(--ims-warn)", t: "var(--ims-warn-bg)", icon: "!", cls: "primary", defaultTitle: "Confirm action",    defaultYes: "Continue",   defaultNo: "Cancel" },
        "discard":    { c: "var(--ims-warn)", t: "var(--ims-warn-bg)", icon: "?", cls: "danger",  defaultTitle: "Discard changes?",  defaultYes: "Discard",    defaultNo: "Keep editing" },
        "question":   { c: "var(--ims-warn)", t: "var(--ims-warn-bg)", icon: "?", cls: "primary", defaultTitle: "Confirm",           defaultYes: "Confirm",    defaultNo: "Cancel" },
        "done":       { c: "var(--ims-ok)",   t: "var(--ims-ok-bg)",   icon: "✓", cls: "primary", defaultTitle: "Completed",         defaultYes: "Done",       defaultNo: null },
        "success":    { c: "var(--ims-ok)",   t: "var(--ims-ok-bg)",   icon: "✓", cls: "primary", defaultTitle: "Success",           defaultYes: "Done",       defaultNo: null },
        "info":       { c: "var(--ims-info)", t: "var(--ims-info-bg)", icon: "i", cls: "primary", defaultTitle: "Notice",            defaultYes: "OK",         defaultNo: null }
    };

    var DEFAULT_MESSAGES = {
        created:     function (e) { return (e || "Record") + " created successfully."; },
        updated:     function (e) { return (e || "Record") + " updated successfully."; },
        deleted:     function (e) { return (e || "Record") + " deleted successfully."; },
        activated:   function (e) { return (e || "Record") + " activated successfully."; },
        deactivated: function (e) { return (e || "Record") + " deactivated successfully."; },
        failed:      "Something went wrong. Please try again.",
        validation:  "Please correct the highlighted fields.",
        duplicate:   function (e) { return (e || "Record") + " already exists."; },
        inUse:       function (e) { return "This " + String(e || "record").toLowerCase() + " is in use and cannot be deleted."; },
        forbidden:   "You do not have permission to perform this action.",
        notFound:    "The requested record could not be found.",
        session:     "Your session has expired. Please log in again.",
        network:     "Network connection error. Please check your internet connection and try again."
    };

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
        if (/System\.\w+Exception|at\s+[A-Za-z0-9_.]+\(|SqlException|REFERENCE constraint|Violation of (UNIQUE|PRIMARY) KEY/i.test(trimmed)) {
            if (/REFERENCE constraint/i.test(trimmed)) return DEFAULT_MESSAGES.inUse("record");
            if (/UNIQUE KEY|duplicate/i.test(trimmed)) return DEFAULT_MESSAGES.duplicate("Record");
            return fallback || DEFAULT_MESSAGES.failed;
        }
        return trimmed;
    }

    // ------------------------------------------------------------------------
    // 1. Toast Container & Notifications
    // ------------------------------------------------------------------------

    function getToastContainer() {
        var box = document.getElementById("toast-container");
        if (!box) {
            box = document.createElement("div");
            box.id = "toast-container";
            box.setAttribute("aria-live", "polite");
            document.body.appendChild(box);
        }
        return box;
    }

    function showToast(type, message, title, durationOverride) {
        var normType = TOAST_SPEC[type] ? type : "info";
        var spec = TOAST_SPEC[normType];
        var cleanMsg = sanitizeMessage(message, normType === "error" ? DEFAULT_MESSAGES.failed : "");
        if (!cleanMsg) return null;

        var box = getToastContainer();
        var dur = typeof durationOverride === "number" && durationOverride > 0 ? durationOverride : spec.duration;

        var el = document.createElement("div");
        el.className = "toast-" + normType;
        el.setAttribute("role", normType === "error" ? "alert" : "status");
        el.style.setProperty("--dur", dur + "ms");

        el.innerHTML =
            '<div class="toast-title"></div>' +
            '<div class="toast-message"></div>' +
            '<button type="button" class="toast-close-button" aria-label="Close">&times;</button>' +
            '<div class="toast-progress"></div>';

        el.querySelector(".toast-title").textContent = title || spec.title;
        el.querySelector(".toast-message").textContent = cleanMsg;

        var timer = null;
        var left = dur;
        var start = 0;

        function close() {
            clearTimeout(timer);
            if (el.parentNode) el.parentNode.removeChild(el);
        }

        function run() {
            start = Date.now();
            timer = setTimeout(close, Math.max(0, left));
        }

        el.addEventListener("mouseenter", function () {
            clearTimeout(timer);
            left -= (Date.now() - start);
        });
        el.addEventListener("mouseleave", run);
        el.querySelector(".toast-close-button").addEventListener("click", close);

        box.prepend(el);
        run();
        return el;
    }

    function clearToasts() {
        var box = document.getElementById("toast-container");
        if (box) box.innerHTML = "";
    }

    // ------------------------------------------------------------------------
    // 2. Alert & Confirm Dialog (<dialog class="ims-dialog">)
    // ------------------------------------------------------------------------

    var activeDialogState = null;

    function getDialogElement() {
        var dlg = document.getElementById("imsGlobalDialog");
        if (!dlg) {
            dlg = document.createElement("dialog");
            dlg.id = "imsGlobalDialog";
            dlg.className = "ims-dialog";
            dlg.setAttribute("aria-labelledby", "imsDlgTitle");
            dlg.setAttribute("aria-describedby", "imsDlgMsg");
            dlg.innerHTML =
                '<form method="dialog">' +
                    '<div class="ims-dlg-body">' +
                        '<div class="ims-dlg-ico" id="imsDlgIcon" aria-hidden="true"></div>' +
                        '<div class="ims-dlg-content">' +
                            '<h2 class="ims-dlg-ttl" id="imsDlgTitle"></h2>' +
                            '<p class="ims-dlg-msg" id="imsDlgMsg"></p>' +
                        '</div>' +
                    '</div>' +
                    '<div class="ims-dlg-foot">' +
                        '<button type="button" class="ims-dlg-btn" id="imsDlgNo"></button>' +
                        '<button type="button" class="ims-dlg-btn primary" id="imsDlgYes"></button>' +
                    '</div>' +
                '</form>';
            document.body.appendChild(dlg);

            var noBtn = document.getElementById("imsDlgNo");
            var yesBtn = document.getElementById("imsDlgYes");

            function cancelCurrent() {
                if (!activeDialogState) {
                    if (dlg.open) dlg.close();
                    return;
                }
                if (activeDialogState.busy) return;
                var resolve = activeDialogState.resolve;
                activeDialogState = null;
                if (dlg.open) dlg.close();
                if (resolve) resolve(false);
            }

            noBtn.addEventListener("click", cancelCurrent);

            dlg.addEventListener("click", function (e) {
                if (e.target === dlg) cancelCurrent();
            });

            dlg.addEventListener("cancel", function (e) {
                if (activeDialogState && activeDialogState.busy) {
                    e.preventDefault();
                    return;
                }
                var state = activeDialogState;
                activeDialogState = null;
                if (state && state.resolve) state.resolve(false);
            });

            yesBtn.addEventListener("click", function () {
                if (!activeDialogState || activeDialogState.busy) return;
                var state = activeDialogState;
                var cb = state.onConfirm;

                if (typeof cb !== "function") {
                    activeDialogState = null;
                    if (dlg.open) dlg.close();
                    if (state.resolve) state.resolve(true);
                    return;
                }

                var origText = yesBtn.textContent;
                var finished = false;

                function finish() {
                    if (finished) return;
                    finished = true;
                    state.busy = false;
                    yesBtn.disabled = false;
                    noBtn.disabled = false;
                    yesBtn.textContent = origText;
                    activeDialogState = null;
                    if (dlg.open) dlg.close();
                    if (state.resolve) state.resolve(true);
                }

                if (cb.length > 0) {
                    state.busy = true;
                    yesBtn.disabled = true;
                    noBtn.disabled = true;
                    yesBtn.textContent = "Please wait...";
                    try {
                        var res = cb(finish);
                        if (res && typeof res.then === "function") {
                            res.then(finish, finish);
                        }
                    } catch (err) {
                        finish();
                    }
                } else {
                    try {
                        var syncRes = cb();
                        if (syncRes && typeof syncRes.then === "function") {
                            state.busy = true;
                            yesBtn.disabled = true;
                            noBtn.disabled = true;
                            syncRes.then(finish, finish);
                            return;
                        }
                    } catch (err2) { }
                    finish();
                }
            });
        }
        return dlg;
    }

    function resolveDialogKind(options) {
        if (options.kind && DIALOG_KINDS[options.kind]) return options.kind;
        var text = ((options.confirmText || "") + " " + (options.title || "") + " " + (options.message || "")).toLowerCase();
        if (options.type === "success" || options.type === "done") return "done";
        if (options.type === "info") return "info";
        if (options.type === "danger" || options.type === "error") return "delete";
        if (/deactivate|archive|disable/.test(text)) return "deactivate";
        if (/discard|unsaved/.test(text)) return "discard";
        if (/delete|remove/.test(text)) return "delete";
        if (options.type === "warning") return "warning";
        return "warning";
    }

    function openDialog(options) {
        options = options || {};
        var dlg = getDialogElement();
        var kindKey = resolveDialogKind(options);
        var spec = DIALOG_KINDS[kindKey] || DIALOG_KINDS.warning;

        var ico = document.getElementById("imsDlgIcon");
        var ttl = document.getElementById("imsDlgTitle");
        var msg = document.getElementById("imsDlgMsg");
        var noBtn = document.getElementById("imsDlgNo");
        var yesBtn = document.getElementById("imsDlgYes");

        ico.style.setProperty("--c", spec.c);
        ico.style.setProperty("--t", spec.t);
        ico.textContent = options.iconChar || spec.icon;

        ttl.textContent = options.title || spec.defaultTitle;

        var rawMessage = options.message || "Are you sure you want to proceed?";
        if (options.allowHtml === true || /<\s*(b|strong|br|em|span)\b/i.test(rawMessage)) {
            msg.innerHTML = rawMessage;
        } else {
            msg.textContent = rawMessage;
        }

        var showCancel = options.cancelText !== null && (options.showCancel !== false) && spec.defaultNo !== null || (typeof options.cancelText === "string" && options.cancelText.length > 0);
        if (options.cancelText === null || options.showCancel === false) {
            showCancel = false;
        }

        if (showCancel) {
            noBtn.hidden = false;
            noBtn.textContent = options.cancelText || spec.defaultNo || "Cancel";
        } else {
            noBtn.hidden = true;
            noBtn.textContent = "";
        }

        var btnStyle = options.confirmStyle || spec.cls;
        yesBtn.className = "ims-dlg-btn " + (btnStyle === "danger" ? "danger" : "primary");
        yesBtn.textContent = options.confirmText || spec.defaultYes;
        yesBtn.disabled = false;
        noBtn.disabled = false;

        return new Promise(function (resolve) {
            if (dlg.open) dlg.close();
            activeDialogState = {
                busy: false,
                onConfirm: options.onConfirm,
                resolve: resolve
            };
            dlg.showModal();
            (showCancel ? noBtn : yesBtn).focus();
        });
    }

    var confirmApi = {
        show: function (options) {
            return openDialog(options);
        },
        alert: function (message, options) {
            var opts = typeof options === "object" && options ? Object.assign({}, options) : {};
            if (typeof options === "string") opts.title = options;
            opts.message = message;
            opts.cancelText = null;
            opts.showCancel = false;
            if (!opts.kind && !opts.type) opts.kind = "info";
            if (!opts.confirmText) opts.confirmText = "OK";
            return openDialog(opts);
        },
        delete: function (targetNameOrOptions, onConfirm) {
            var opts = {};
            if (typeof targetNameOrOptions === "string") {
                var str = targetNameOrOptions;
                opts = {
                    kind: "delete",
                    title: "Delete record?",
                    message: (str.indexOf("?") > -1 || str.indexOf("<") > -1)
                        ? str
                        : (str ? "<b>" + escapeHtml(str) + "</b> will be permanently removed. This can\u2019t be undone." : "This record will be permanently removed. This can\u2019t be undone."),
                    confirmText: "Delete",
                    cancelText: "Cancel",
                    onConfirm: onConfirm
                };
            } else if (typeof targetNameOrOptions === "object" && targetNameOrOptions) {
                opts = Object.assign({ kind: "delete" }, targetNameOrOptions);
                if (onConfirm) opts.onConfirm = onConfirm;
            }
            return openDialog(opts);
        }
    };

    function showConfirm(message, optionsOrCallback, maybeCallback) {
        var opts = {};
        if (typeof optionsOrCallback === "function") {
            opts = { onConfirm: optionsOrCallback };
        } else {
            opts = Object.assign({}, optionsOrCallback || {});
            if (typeof maybeCallback === "function") opts.onConfirm = maybeCallback;
        }
        opts.message = message || opts.message || "Are you sure you want to proceed?";
        return openDialog(opts);
    }

    // ------------------------------------------------------------------------
    // 3. Field-Level Validation & HTTP Error Mapping
    // ------------------------------------------------------------------------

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
            showToast("error", DEFAULT_MESSAGES.failed);
            return false;
        }
        var status = res.status || (res.success === true ? "success" : "error");
        if (status === "success") {
            showToast("success", res.message || fallbackSuccessMsg || "Completed successfully.");
            return true;
        }
        if (res.errors && Object.keys(res.errors).length > 0 && formSelector) {
            showFieldErrors(formSelector, res.errors);
        }
        if (status === "warning") {
            showToast("warning", res.message || DEFAULT_MESSAGES.validation);
            return false;
        }
        showToast("error", res.message || DEFAULT_MESSAGES.failed);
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
        showToast(mapped.status, mapped.message);
        return mapped;
    }

    if ($) {
        // Global safety net for unhandled jQuery AJAX failures
        $(document).ajaxError(function (_event, jqXHR, settings) {
            if (!jqXHR || jqXHR._imsAlertHandled || jqXHR.statusText === "abort") return;
            if (settings && settings.suppressGlobalAlert) return;
            var mapped = mapHttpError(jqXHR);
            showToast(mapped.status, mapped.message);
        });

        // Global interceptor for inline delete buttons
        $(document).on("click", ".confirm-delete-btn, [data-confirm-delete], .btn-delete-confirm, .action-delete-btn", function (e) {
            var $btn = $(this);
            var targetModalId = $btn.attr("data-bs-target") || $btn.attr("href") || ("#deleteModal-" + $btn.data("id"));
            var $inlineModal = $(targetModalId);

            if ($inlineModal.length && $inlineModal.hasClass("modal")) {
                e.preventDefault();
                e.stopImmediatePropagation();

                if (window.bootstrap && bootstrap.Modal) {
                    var bsInstance = bootstrap.Modal.getInstance($inlineModal[0]);
                    if (bsInstance) bsInstance.hide();
                }

                var modalMsg = ($inlineModal.find(".modal-body").html() || "").trim();
                if (!modalMsg) {
                    var rowName = $btn.closest("tr").find("td:nth-child(2), td:nth-child(3)").first().text().trim();
                    modalMsg = rowName
                        ? "<b>" + escapeHtml(rowName) + "</b> will be permanently deleted. This can\u2019t be undone."
                        : "This record will be permanently deleted. This can\u2019t be undone.";
                }

                confirmApi.delete(modalMsg, function (done) {
                    var $doDeleteBtn = $inlineModal.find(".do-delete-btn");
                    if ($doDeleteBtn.length) {
                        $doDeleteBtn.trigger("click");
                    }
                    done();
                });
                return false;
            }
        });
    }

    // Stop Bootstrap native toggle from opening duplicate inline delete modals
    document.addEventListener("click", function (e) {
        var btn = e.target.closest && e.target.closest(".confirm-delete-btn, [data-confirm-delete], .btn-delete-confirm, .action-delete-btn");
        if (btn && btn.getAttribute("data-bs-toggle") === "modal") {
            btn.removeAttribute("data-bs-toggle");
        }
    }, true);

    var api = {
        success: function (msg, title) { return showToast("success", msg, title); },
        warning: function (msg, title) { return showToast("warning", msg, title); },
        error:   function (msg, title) { return showToast("error", msg, title); },
        info:    function (msg, title) { return showToast("info", msg, title); },
        toast:   showToast,
        clear:   clearToasts,
        confirm: showConfirm,
        dialog:  openDialog,
        alert:   confirmApi.alert,
        messages: DEFAULT_MESSAGES,
        handleResponse: handleResponse,
        handleAjaxError: handleAjaxError,
        showFieldErrors: showFieldErrors,
        clearFieldErrors: clearFieldErrors,
        fromFlash: function (flash) {
            if (!flash || !flash.message) return;
            showToast(flash.status || "info", flash.message, flash.title);
        }
    };

    // Unified compatibility shim for any existing toastr.* callers
    window.toastr = {
        options: {},
        success: function (msg, title) { return showToast("success", msg, title); },
        error:   function (msg, title) { return showToast("error", msg, title); },
        warning: function (msg, title) { return showToast("warning", msg, title); },
        info:    function (msg, title) { return showToast("info", msg, title); },
        clear:   clearToasts,
        remove:  clearToasts
    };

    window.IMSConfirm = confirmApi;
    window.IMSAlert = api;
    window.alertSystem = api;
})(window, window.jQuery);
