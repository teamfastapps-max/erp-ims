/* ==========================================================================
   Timetable Form — Cascading Masters, Period Auto-fill & Live Clash Detection
   Requires: jQuery, Dropdown helper, IMSAlert
   ========================================================================== */
(function () {
    "use strict";

    function initDropdownIfEmpty(selector, entityType, defaultText) {
        var $el = $(selector);
        if (!$el.length || typeof Dropdown === "undefined" || !Dropdown.load) return;
        if ($el.find("option").length <= 1) {
            Dropdown.load({
                element: selector,
                entityType: entityType,
                defaultText: defaultText,
                includeDefault: true,
                selectedValue: $el.data("selected-value")
            });
        }
    }

    function loadBatchSubjects(batchId, selectedSubjectId) {
        if (!batchId) return;
        $.get("/AcademicDelivery/GetBatchSubjects", { batchId: batchId }, function (res) {
            if (!res || !res.success || !Array.isArray(res.data) || res.data.length === 0) return;
            var $sub = $("#TT_SubjectId");
            var currentVal = selectedSubjectId || $sub.val();
            $sub.empty().append($("<option>").val("").text("-- Select Subject --"));
            res.data.forEach(function (item) {
                var $opt = $("<option>").val(item.value).text(item.text);
                if (currentVal && item.value.toLowerCase() === currentVal.toLowerCase()) {
                    $opt.prop("selected", true);
                }
                $sub.append($opt);
            });
        });
    }

    function tryAutoFillTimesFromSlotText() {
        var text = $("#TT_PeriodSlotId option:selected").text() || "";
        // Matches patterns like "Period 1 (09:00 - 09:45)" or "09:00-09:45"
        var m = text.match(/(\d{2}:\d{2})\s*[-–]\s*(\d{2}:\d{2})/);
        if (m) {
            $("#TT_StartTime").val(m[1]);
            $("#TT_EndTime").val(m[2]).trigger("change");
        }
    }

    var conflictTimer = null;
    function checkLiveConflict() {
        clearTimeout(conflictTimer);
        conflictTimer = setTimeout(function () {
            var batchId = $("#TT_BatchId").val();
            var dayOfWeek = $("#TT_DayOfWeek").val();
            var startTime = $("#TT_StartTime").val();
            var endTime = $("#TT_EndTime").val();
            if (!batchId || !dayOfWeek || !startTime || !endTime) {
                $("#ttConflictBanner").addClass("d-none");
                return;
            }
            $.get("/Timetable/CheckConflict", {
                batchId: batchId,
                dayOfWeek: dayOfWeek,
                startTime: startTime,
                endTime: endTime,
                staffId: $("#TT_StaffId").val() || null,
                classroomId: $("#TT_ClassroomId").val() || null,
                effectiveFrom: $("#TT_EffectiveFrom").val() || null,
                effectiveTo: $("#TT_EffectiveTo").val() || null,
                excludeId: $("#TT_Id").val() || null
            }, function (res) {
                if (res && res.conflict && res.message) {
                    $("#ttConflictBannerText").text(res.message);
                    $("#ttConflictBanner").removeClass("d-none").addClass("d-flex");
                } else {
                    $("#ttConflictBanner").addClass("d-none").removeClass("d-flex");
                }
            });
        }, 250);
    }

    $(function () {
        initDropdownIfEmpty("#TT_BranchId", "Branch", "-- Select Branch --");
        initDropdownIfEmpty("#TT_BatchId", "Batch", "-- Select Batch --");
        initDropdownIfEmpty("#TT_SubjectId", "Subject", "-- Select Subject --");
        initDropdownIfEmpty("#TT_StaffId", "Teacher", "-- Select Teacher --");
        initDropdownIfEmpty("#TT_ClassroomId", "Classroom", "-- Optional Room --");
        initDropdownIfEmpty("#TT_PeriodSlotId", "PeriodSlot", "-- Select Period Slot --");
        initDropdownIfEmpty("#TT_DayOfWeek", "DayOfWeek", "-- Select Day --");

        $("#TT_BatchId").on("change", function () {
            loadBatchSubjects($(this).val());
            checkLiveConflict();
        });

        $("#TT_PeriodSlotId").on("change", function () {
            tryAutoFillTimesFromSlotText();
        });

        $("#TT_DayOfWeek, #TT_StartTime, #TT_EndTime, #TT_StaffId, #TT_ClassroomId, #TT_EffectiveFrom, #TT_EffectiveTo").on("change", function () {
            checkLiveConflict();
        });

        $("#ttCreateForm, #ttEditForm").on("submit", function (e) {
            e.preventDefault();
            var $form = $(this);
            var $btn = $("#btnSaveTimetable");
            var originalHtml = $btn.html();

            $form.find(".is-invalid").removeClass("is-invalid");
            $form.find(".field-error").empty();

            $btn.prop("disabled", true).html('<span class="spinner-border spinner-border-sm me-1"></span> Saving...');
            $.ajax({
                url: $form.attr("action"),
                type: "POST",
                data: $form.serialize(),
                success: function (r) {
                    if (IMSAlert.handleResponse(r, "Timetable entry saved successfully.", "#" + $form.attr("id"))) {
                        setTimeout(function () { window.location.href = "/Timetable/Index"; }, 700);
                    } else {
                        $btn.prop("disabled", false).html(originalHtml);
                    }
                },
                error: function (xhr) {
                    IMSAlert.handleAjaxError(xhr, "#" + $form.attr("id"));
                    $btn.prop("disabled", false).html(originalHtml);
                }
            });
        });

        $("input, select").on("change input", function () {
            $(this).removeClass("is-invalid");
            var name = $(this).attr("id") || $(this).attr("name");
            if (name) $(".field-error[data-for='" + name + "']").empty();
        });
    });
})();
