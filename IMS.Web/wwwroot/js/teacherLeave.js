/* Teacher Leave — client-side logic using IMSAlert / IMSConfirm and IMSDatePicker */
(function () {
    "use strict";

    function showSuccess(msg) { if (window.IMSAlert) IMSAlert.success(msg); }
    function showError(msg) { if (window.IMSAlert) IMSAlert.error(msg); }

    function clearFieldErrors($form) {
        $form.find(".is-invalid").removeClass("is-invalid");
        $form.find(".field-error").text("");
    }

    function setFieldError($field, message) {
        $field.addClass("is-invalid");
        $field.closest(".col-md-6, .col-md-4, .col-md-3, .col-12, .ims-field")
            .find(".field-error[data-for='" + $field.attr("name") + "']")
            .text(message);
    }

    function parseAnyDate(str) {
        if (!str) return null;
        var s = String(str).trim();
        if (/^\d{4}-\d{2}-\d{2}$/.test(s)) {
            var p = s.split("-");
            return new Date(Number(p[0]), Number(p[1]) - 1, Number(p[2]));
        }
        if (/^\d{2}\/\d{2}\/\d{4}$/.test(s)) {
            var q = s.split("/");
            return new Date(Number(q[2]), Number(q[1]) - 1, Number(q[0]));
        }
        var d = new Date(s);
        return isNaN(d.getTime()) ? null : d;
    }

    function getDateFieldValue(selector, $fallbackEl) {
        if (window.IMSDatePicker && typeof IMSDatePicker.getValue === "function") {
            var v = IMSDatePicker.getValue(selector);
            if (v) return v;
        }
        return ($fallbackEl && $fallbackEl.val()) ? String($fallbackEl.val()).trim() : "";
    }

    function validateApplyForm($form) {
        clearFieldErrors($form);
        var isValid = true;
        var errors = [];

        var $leaveType = $form.find("[name='LeaveType']");
        if (!$leaveType.val()) {
            setFieldError($leaveType, "Leave type is required.");
            errors.push("Leave type is required.");
            isValid = false;
        }

        var $from = $form.find("[name='FromDate']");
        var $to = $form.find("[name='ToDate']");
        var fromVal = getDateFieldValue("#FromDate", $from);
        var toVal = getDateFieldValue("#ToDate", $to);

        if (!fromVal) {
            setFieldError($from, "From date is required.");
            errors.push("From date is required.");
            isValid = false;
        }
        if (!toVal) {
            setFieldError($to, "To date is required.");
            errors.push("To date is required.");
            isValid = false;
        }

        var fromDt = parseAnyDate(fromVal);
        var toDt = parseAnyDate(toVal);
        if (fromDt && toDt && toDt < fromDt) {
            setFieldError($to, "To date cannot be before From date.");
            errors.push("To date cannot be before From date.");
            isValid = false;
        }

        if (!isValid) showError(errors[0]);
        return isValid;
    }

    function wireApplyForm() {
        $(document).on("submit", "#applyLeaveForm", function (e) {
            e.preventDefault();
            var $form = $(this);
            if (!validateApplyForm($form)) return;

            var $btn = $form.find("button[type='submit']");
            var original = $btn.html();
            $btn.prop("disabled", true).html('<span class="spinner-border spinner-border-sm me-1"></span> Submitting...');

            $.ajax({
                url: "/TeacherLeave/ApplyTeacherLeave",
                type: "POST",
                data: $form.serialize(),
                success: function (res) {
                    if (res && res.success) {
                        showSuccess(res.message || "Leave request submitted.");
                        setTimeout(function () { window.location.reload(); }, 700);
                    } else {
                        showError((res && res.message) || "Something went wrong.");
                        $btn.prop("disabled", false).html(original);
                    }
                },
                error: function (xhr) {
                    var msg = (xhr.responseJSON && xhr.responseJSON.message) || xhr.statusText || "Request failed.";
                    showError(msg);
                    $btn.prop("disabled", false).html(original);
                }
            });
        });
    }

    function wireApproveReject() {
        $(document).on("click", ".approve-leave-btn", function () {
            var id = $(this).data("id");
            var $btn = $(this);
            $btn.prop("disabled", true);

            $.ajax({
                url: "/TeacherLeave/ApproveTeacherLeave",
                type: "POST",
                data: { id: id, __RequestVerificationToken: $("input[name='__RequestVerificationToken']").val() },
                success: function (res) {
                    if (res && res.success) { showSuccess(res.message); setTimeout(function () { window.location.reload(); }, 600); }
                    else { showError((res && res.message) || "Unable to approve leave."); $btn.prop("disabled", false); }
                },
                error: function () { showError("Request failed."); $btn.prop("disabled", false); }
            });
        });

        $(document).on("click", ".do-reject-btn", function () {
            var $modal = $(this).closest(".modal");
            var id = $modal.data("leave-id");
            var reason = $modal.find(".reject-reason-input").val();

            if (!reason || !reason.trim()) {
                showError("A rejection reason is required.");
                return;
            }

            var $btn = $(this);
            $btn.prop("disabled", true).html('<span class="spinner-border spinner-border-sm me-1"></span> Rejecting...');

            $.ajax({
                url: "/TeacherLeave/RejectTeacherLeave",
                type: "POST",
                data: { id: id, rejectionReason: reason, __RequestVerificationToken: $("input[name='__RequestVerificationToken']").val() },
                success: function (res) {
                    $modal.modal("hide");
                    if (res && res.success) { showSuccess(res.message); setTimeout(function () { window.location.reload(); }, 600); }
                    else { showError((res && res.message) || "Unable to reject leave."); }
                },
                error: function () { $modal.modal("hide"); showError("Request failed."); },
                complete: function () { $btn.prop("disabled", false).html("Reject"); }
            });
        });
    }

    function doCancelRequest(id, $btn) {
        $btn.prop("disabled", true);
        $.ajax({
            url: "/TeacherLeave/CancelTeacherLeave",
            type: "POST",
            data: { id: id, __RequestVerificationToken: $("input[name='__RequestVerificationToken']").val() },
            success: function (res) {
                if (res && res.success) { showSuccess(res.message); setTimeout(function () { window.location.reload(); }, 600); }
                else { showError((res && res.message) || "Unable to cancel leave."); $btn.prop("disabled", false); }
            },
            error: function () { showError("Request failed."); $btn.prop("disabled", false); }
        });
    }

    function wireCancel() {
        $(document).on("click", ".cancel-leave-btn", function () {
            var id = $(this).data("id");
            var $btn = $(this);

            if (window.IMSConfirm && typeof IMSConfirm.confirm === "function") {
                IMSConfirm.confirm({
                    kind: "warning",
                    title: "Cancel leave request?",
                    message: "This will withdraw your pending leave request.",
                    yesText: "Cancel request",
                    noText: "Keep"
                }, function (done) {
                    doCancelRequest(id, $btn);
                    if (typeof done === "function") done();
                });
            } else {
                doCancelRequest(id, $btn);
            }
        });
    }

    $(function () {
        wireApplyForm();
        wireApproveReject();
        wireCancel();
    });

    $(document).on("click", ".edit-leave-btn", function () {
        var $btn = $(this);
        var typeVal = $btn.data("type");
        var fromVal = $btn.data("from");
        var toVal = $btn.data("to");

        $("#editLeaveModal .edit-leave-id").val($btn.data("id"));
        $("#editLeaveModal .edit-leave-type").val(typeVal);
        $("#editLeaveModal .edit-leave-reason").val($btn.data("reason") || "");

        if (window.IMSDatePicker && typeof IMSDatePicker.setValue === "function") {
            IMSDatePicker.setValue("#editFromDate", fromVal);
            IMSDatePicker.setValue("#editToDate", toVal);
        } else {
            $("#editLeaveModal .edit-leave-from").val(fromVal);
            $("#editLeaveModal .edit-leave-to").val(toVal);
        }
    });

    $(document).on("click", ".do-edit-btn", function () {
        var $modal = $("#editLeaveModal");
        var id = $modal.find(".edit-leave-id").val();
        var leaveType = $modal.find(".edit-leave-type").val();
        var from = getDateFieldValue("#editFromDate", $modal.find(".edit-leave-from"));
        var to = getDateFieldValue("#editToDate", $modal.find(".edit-leave-to"));

        if (!leaveType) { showError("Leave type is required."); return; }
        if (!from || !to) { showError("From and To dates are required."); return; }

        var fromDt = parseAnyDate(from);
        var toDt = parseAnyDate(to);
        if (fromDt && toDt && toDt < fromDt) { showError("To date cannot be before From date."); return; }

        var $btn = $(this);
        $btn.prop("disabled", true).html('<span class="spinner-border spinner-border-sm me-1"></span> Saving...');

        $.ajax({
            url: "/TeacherLeave/EditTeacherLeave",
            type: "POST",
            data: {
                id: id,
                LeaveType: leaveType,
                FromDate: from,
                ToDate: to,
                Reason: $modal.find(".edit-leave-reason").val(),
                __RequestVerificationToken: $("input[name='__RequestVerificationToken']").val()
            },
            success: function (res) {
                $modal.modal("hide");
                if (res && res.success) { showSuccess(res.message); setTimeout(function () { window.location.reload(); }, 600); }
                else { showError((res && res.message) || "Unable to update leave."); }
            },
            error: function () { $modal.modal("hide"); showError("Request failed."); },
            complete: function () { $btn.prop("disabled", false).html("Save changes"); }
        });
    });
})();
