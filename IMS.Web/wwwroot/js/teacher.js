/* ==========================================================================
   Teacher Module — client-side logic
   Mirrors student.js: no server-side DataAnnotations by design, AJAX
   create/edit/delete with toastr (or the shared fallback toast if toastr
   isn't loaded).
   ========================================================================== */

(function () {
    "use strict";
    if (window.__imsTeacherJsLoaded) return;   
    window.__imsTeacherJsLoaded = true;    

    function showSuccess(message) {
        if (window.IMSAlert) IMSAlert.success(message);
    }

    function showError(message) {
        if (window.IMSAlert) IMSAlert.error(message);
    }

    // ------------------------------------------------------------------
    // Validation
    // ------------------------------------------------------------------

    const EMAIL_REGEX = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    const PHONE_REGEX = /^[0-9+\-\s()]{7,20}$/;
    // Mirrors TeacherService.IsStrongPassword on the server: 8+ chars,
    // at least one uppercase, one lowercase, one digit, one special character.
    const STRONG_PASSWORD_REGEX = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).{8,}$/;

    function clearFieldErrors($form) {
        $form.find(".is-invalid").removeClass("is-invalid");
        $form.find(".field-error").text("");
    }

    function setFieldError($field, message) {
        $field.addClass("is-invalid");
        const $errorEl = $field.closest(".form-group, .col-md-3, .col-md-4, .col-md-6, .col-md-12, .col-12")
            .find(".field-error[data-for='" + $field.attr("name") + "']");
        if ($errorEl.length) $errorEl.text(message);
    }

    /**
     * Validates the teacher form. isCreate controls whether Email/Password
     * are required (they're absent from the DOM entirely on Edit, so the
     * jQuery lookups below just no-op there).
     */
    function validateTeacherForm($form, isCreate) {
        clearFieldErrors($form);
        let isValid = true;
        const errors = [];

        function required($field, label) {
            const val = ($field.val() || "").toString().trim();
            if (!val || val === "00000000-0000-0000-0000-000000000000") {
                setFieldError($field, label + " is required.");
                errors.push(label + " is required.");
                isValid = false;
            }
        }

        required($form.find("[name='FirstName']"), "First name");
        required($form.find("[name='LastName']"), "Last name");
        required($form.find("[name='CustomRoleId']"), "Role");
        required($form.find("[name='T_BranchId']"), "Branch");
        required($form.find("[name='T_Designation']"), "Designation");
        required($form.find("[name='T_Department']"), "Department");
        required($form.find("[name='T_Status']"), "Status");

        const $email = $form.find("[name='Email']");
        const emailVal = ($email.val() || "").toString().trim();
        if (isCreate) required($email, "Email");
        if (emailVal && !EMAIL_REGEX.test(emailVal)) {
            setFieldError($email, "Enter a valid email address.");
            errors.push("Enter a valid email address.");
            isValid = false;
        }

        if (isCreate) {
            const $password = $form.find("[name='Password']");
            const $passwordHint = $form.find("#passwordHint");
            const passwordVal = $password.val() || "";

            if (!passwordVal || !STRONG_PASSWORD_REGEX.test(passwordVal)) {
                $password.addClass("is-invalid");
                $passwordHint.removeClass("text-muted").addClass("text-danger");
                errors.push(passwordVal ? "Password does not meet the strength requirements." : "Password is required.");
                isValid = false;
            } else {
                $password.removeClass("is-invalid");
                $passwordHint.removeClass("text-danger").addClass("text-muted");
            }
        }

        const $phone = $form.find("[name='Phone']");
        const phoneVal = ($phone.val() || "").toString().trim();
        if (phoneVal && !PHONE_REGEX.test(phoneVal)) {
            setFieldError($phone, "Enter a valid phone number.");
            errors.push("Enter a valid phone number.");
            isValid = false;
        }

        if (!isValid) {
            if (window.IMSLoader) IMSLoader.hidePage();
            const $firstErr = $form.find(".is-invalid").first();
            if ($firstErr.length) $firstErr.trigger("focus");
            showError(errors[0] || "Please correct the highlighted fields.");
        }

        return isValid;
    }

    $(document).on("input", "#teacherCreateForm [name='Password']", function () {
        const $password = $(this);
        const $passwordHint = $password.closest("form").find("#passwordHint");
        const isValidPwd = STRONG_PASSWORD_REGEX.test($password.val() || "");
        $password.toggleClass("is-invalid", !isValidPwd);
        $passwordHint.toggleClass("text-danger", !isValidPwd).toggleClass("text-muted", isValidPwd);
    });

    // ------------------------------------------------------------------
    // AJAX form submit (Create / Edit)
    // ------------------------------------------------------------------

    function wireAjaxFormSubmit(formSelector, ajaxUrl, isCreate) {
        $(document).on("submit", formSelector, function (e) {
            e.preventDefault();
            const $form = $(this);

            if (!validateTeacherForm($form, isCreate)) return;

            const $submitBtn = $form.find("button[type='submit']");
            if (window.IMSLoader) {
                IMSLoader.buttonStart($submitBtn, "Saving…");
            } else {
                $submitBtn.prop("disabled", true);
            }

            $.ajax({
                url: ajaxUrl,
                type: "POST",
                data: $form.serialize(),
                success: function (response) {
                    if (response.success) {
                        showSuccess(response.message || "Saved successfully.");
                        if (window.IMSLoader) IMSLoader.showPage("Loading teachers…");
                        setTimeout(function () {
                            window.location.href = "/Teachers/Index";
                        }, 700);
                    } else {
                        showError(response.message || "Something went wrong.");

                        if (response.message && response.message.toLowerCase().indexOf("email") >= 0) {
                            const $email = $form.find("[name='Email']");
                            $email.addClass("is-invalid");
                            $form.find(".field-error[data-for='Email']").text(response.message);
                        }

                        if (window.IMSLoader) IMSLoader.buttonStop($submitBtn);
                        else $submitBtn.prop("disabled", false);
                    }
                },
                error: function (xhr) {
                    showError("Request failed: " + (xhr.responseText || xhr.statusText));
                    if (window.IMSLoader) IMSLoader.buttonStop($submitBtn);
                    else $submitBtn.prop("disabled", false);
                }
            });
        });
    }

    // ------------------------------------------------------------------
    // AJAX delete (from the Index list)
    // ------------------------------------------------------------------

    function wireAjaxDelete() {
        $(document).on("click", ".confirm-delete-btn", function () {
            const id = $(this).data("id");
            const $modal = $("#deleteModal-" + id);

            $modal.find(".do-delete-btn").off("click").on("click", function () {
                const $btn = $(this);
                if (window.IMSLoader) IMSLoader.buttonStart($btn, "Removing…");
                else $btn.prop("disabled", true);

                $.ajax({
                    url: "/Teachers/DeleteTeacher/" + id,
                    type: "POST",
                    data: { __RequestVerificationToken: $("input[name='__RequestVerificationToken']").val() },
                    success: function (response) {
                        $modal.modal("hide");
                        if (response.success) {
                            showSuccess(response.message || "Removed successfully.");
                            $("#teacher-row-" + id).fadeOut(300, function () { $(this).remove(); });
                        } else {
                            showError(response.message || "Unable to remove teacher.");
                        }
                    },
                    error: function () {
                        $modal.modal("hide");
                        showError("Request failed. Please try again.");
                    },
                    complete: function () {
                        if (window.IMSLoader) IMSLoader.buttonStop($btn);
                        else $btn.prop("disabled", false);
                    }
                });
            });
        });
    }

    // ------------------------------------------------------------------
    // Init
    // ------------------------------------------------------------------

    $(function () {
        wireAjaxFormSubmit("#teacherCreateForm", "/Teachers/AddTeacher", true);
        wireAjaxFormSubmit("#teacherEditForm", "/Teachers/EditTeacher", false);
        wireAjaxDelete();

        $(document).on("input change", "#teacherCreateForm input, #teacherCreateForm select, #teacherEditForm input, #teacherEditForm select", function () {
            const $f = $(this);
            const val = ($f.val() || "").toString().trim();
            if (val && val !== "00000000-0000-0000-0000-000000000000") {
                $f.removeClass("is-invalid");
                const name = $f.attr("name");
                if (name) {
                    $f.closest("form").find(".field-error[data-for='" + name + "']").text("");
                }
            }
        });
    });
})();