/* ==========================================================================
   Home Tasks Module — Client-side logic (IMSAlert standardized)
   - Form validation + FormData upload
   - Batch -> Subject cascading dropdown
   - AJAX Delete with submission-exists guard via IMSAlert.confirm
   - AJAX Toggle Active & Submission Grading
   ========================================================================== */
(function () {
    "use strict";

    function showSuccess(message) { window.IMSAlert && window.IMSAlert.success(message); }
    function showError(message) { window.IMSAlert && window.IMSAlert.error(message); }

    function clearFieldErrors($form) {
        $form.find(".is-invalid").removeClass("is-invalid");
        $form.find(".field-error").text("");
    }

    function setFieldError($field, message) {
        $field.addClass("is-invalid");
        const name = $field.attr("name") || $field.attr("id");
        const $errorEl = $field.closest(".col-md-3, .col-md-4, .col-md-6, .col-md-12, .col-12")
            .find(`.field-error[data-for='${name}']`);
        if ($errorEl.length) $errorEl.text(message);
    }

    function validateHomeTaskForm($form) {
        clearFieldErrors($form);
        let isValid = true;

        function required($field, label) {
            const val = ($field.val() || "").toString().trim();
            if (!val) {
                setFieldError($field, label + " is required.");
                isValid = false;
            }
        }

        required($form.find("[name='HT_BatchId']"), "Batch");
        required($form.find("[name='HT_SubjectId']"), "Subject");
        required($form.find("[name='HT_Title']"), "Task Title");
        required($form.find("[name='HT_Description']"), "Description");
        required($form.find("[name='HT_DueDate']"), "Due Date");

        const $maxMarks = $form.find("[name='HT_MaxMarks']");
        const maxMarksVal = $maxMarks.val();
        if (maxMarksVal !== "" && maxMarksVal !== null && !isNaN(maxMarksVal)) {
            if (parseFloat(maxMarksVal) < 0) {
                setFieldError($maxMarks, "Max marks cannot be negative.");
                isValid = false;
            }
        }

        if (!isValid) {
            showError("Please complete all required fields correctly.");
        }
        return isValid;
    }

    function wireBatchSubjectCascade() {
        $(document).on("change", "#HT_BatchId", function () {
            const batchId = $(this).val();
            const $subject = $("#HT_SubjectId");
            if (!batchId || !$subject.length) return;

            $.get("/AcademicDelivery/GetBatchSubjects", { batchId: batchId }, function (res) {
                if (!res || !res.success || !Array.isArray(res.data) || res.data.length === 0) return;
                const current = $subject.val();
                $subject.empty().append($("<option>").val("").text("Select Subject"));
                res.data.forEach(function (item) {
                    const $opt = $("<option>").val(item.value).text(item.text);
                    if (current && item.value.toLowerCase() === current.toLowerCase()) {
                        $opt.prop("selected", true);
                    }
                    $subject.append($opt);
                });
            });
        });
    }

    function wireAjaxFormSubmit(formSelector, redirectUrl) {
        $(document).on("submit", formSelector, function (e) {
            e.preventDefault();
            const $form = $(this);
            if (!validateHomeTaskForm($form)) return;

            const $submitBtn = $form.find("button[type='submit']");
            const originalText = $submitBtn.html();
            $submitBtn.prop("disabled", true).html('<span class="spinner-border spinner-border-sm me-1"></span> Saving...');

            const formData = new FormData($form[0]);
            $.ajax({
                url: $form.attr("action"),
                type: "POST",
                data: formData,
                processData: false,
                contentType: false,
                success: function (response) {
                    if (window.IMSAlert ? IMSAlert.handleResponse(response, "Home task saved successfully.", $form) : response.success) {
                        setTimeout(function () { window.location.href = redirectUrl; }, 700);
                    } else {
                        $submitBtn.prop("disabled", false).html(originalText);
                    }
                },
                error: function (xhr) {
                    if (window.IMSAlert) IMSAlert.handleAjaxError(xhr, $form);
                    else showError("Something went wrong. Please try again.");
                    $submitBtn.prop("disabled", false).html(originalText);
                }
            });
        });
    }

    function wireToggleActive() {
        $(document).on("change", ".hometask-toggle-active", function () {
            const $switch = $(this);
            const id = $switch.data("id");
            const isActive = $switch.is(":checked");
            const token = $("input[name='__RequestVerificationToken']").val();

            $.ajax({
                url: "/HomeTasks/ToggleActiveAjax",
                type: "POST",
                data: { id: id, isActive: isActive, __RequestVerificationToken: token },
                success: function (response) {
                    if (IMSAlert.handleResponse(response, "Status updated.")) {
                        return;
                    }
                    $switch.prop("checked", !isActive);
                },
                error: function (xhr) {
                    IMSAlert.handleAjaxError(xhr);
                    $switch.prop("checked", !isActive);
                }
            });
        });
    }

    function wireAjaxDelete() {
        $(document).on("click", ".confirm-delete-hometask-btn", function () {
            const id = $(this).data("id");
            const title = $(this).data("title") || "this home task";
            const submissions = parseInt($(this).data("submissions") || "0", 10);
            const token = $("input[name='__RequestVerificationToken']").val();

            const msg = submissions > 0
                ? `Warning: "${title}" already has ${submissions} student submission(s). Deleting it will permanently remove those submissions. Proceed?`
                : `Are you sure you want to delete "${title}"? This action cannot be undone.`;

            IMSAlert.confirm(msg, {
                title: submissions > 0 ? "Delete Home Task With Submissions?" : "Delete Home Task",
                confirmText: "Yes, Delete",
                type: "warning",
                onConfirm: function (done) {
                    $.ajax({
                        url: "/HomeTasks/DeleteAjax",
                        type: "POST",
                        data: {
                            id: id,
                            confirmWithSubmissions: submissions > 0,
                            __RequestVerificationToken: token
                        },
                        success: function (response) {
                            if (IMSAlert.handleResponse(response, "Home task deleted.")) {
                                $("#task-row-" + id).fadeOut(300, function () { $(this).remove(); });
                            }
                        },
                        error: function (xhr) { IMSAlert.handleAjaxError(xhr); },
                        complete: function () { if (typeof done === "function") done(); }
                    });
                }
            });
        });
    }

    function wireGradeSubmission() {
        $(document).on("click", ".btn-open-grade-modal", function () {
            const $btn = $(this);
            $("#grade_HTS_Id").val($btn.data("hts-id"));
            $("#gradeStudentLabel").text($btn.data("student-name") || "Student");
            $("#grade_MarksObtained").val($btn.data("marks") ?? "");
            $("#grade_TeacherRemarks").val($btn.data("remarks") || "");
            $("#gradeSubmissionModal").modal("show");
        });

        $(document).on("submit", "#gradeSubmissionForm", function (e) {
            e.preventDefault();
            const $form = $(this);
            const $btn = $("#btnSaveGrade").prop("disabled", true);
            $.ajax({
                url: "/HomeTasks/GradeSubmission",
                type: "POST",
                data: $form.serialize(),
                success: function (res) {
                    if (IMSAlert.handleResponse(res, "Submission graded successfully.")) {
                        $("#gradeSubmissionModal").modal("hide");
                        setTimeout(function () { window.location.reload(); }, 600);
                    } else {
                        $btn.prop("disabled", false);
                    }
                },
                error: function (xhr) {
                    IMSAlert.handleAjaxError(xhr);
                    $btn.prop("disabled", false);
                }
            });
        });
    }

    $(function () {
        wireBatchSubjectCascade();
        wireAjaxFormSubmit("#homeTaskCreateForm", "/HomeTasks/Index");
        wireAjaxFormSubmit("#homeTaskEditForm", "/HomeTasks/Index");
        wireToggleActive();
        wireAjaxDelete();
        wireGradeSubmission();
    });
})();
