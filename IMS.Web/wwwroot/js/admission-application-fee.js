/* Shared dynamic dropdown + automatic FeeStructure calculation module for AdmissionApplication Create & Edit */
(function (window, $) {
    "use strict";

    function escapeHtml(val) {
        return $("<div>").text(val == null ? "" : String(val)).html();
    }

    function formatMoney(val) {
        var num = Number(val || 0);
        return "₹" + num.toFixed(2);
    }

    window.AdmissionApplicationForm = {
        init: function (opts) {
            opts = opts || {};
            var calcSeq = 0;
            var matchSeq = 0;
            var refreshTimer = null;
            var calcTimer = null;
            var initialLoadDone = false;

            // 1. Date Pickers (matching Staff / Students / Enrollment pages)
            if (typeof IMSDatePicker !== "undefined") {
                IMSDatePicker.init({
                    input: "#AA_DateOfBirth",
                    format: "dd/MM/yyyy",
                    valueFormat: "yyyy-MM-dd",
                    placeholder: "DD/MM/YYYY",
                    allowFutureDates: false
                });
                IMSDatePicker.init({
                    input: "#AA_TransferCertificateDate",
                    format: "dd/MM/yyyy",
                    valueFormat: "yyyy-MM-dd",
                    placeholder: "DD/MM/YYYY",
                    allowFutureDates: false
                });
            }

            // 2. Load all Master & Lookup Dropdowns cleanly
            Dropdown.load({
                element: "#AA_BranchId",
                entityType: "Branch",
                defaultText: "-- Select Campus --",
                includeDefault: true,
                selectedValue: $("#AA_BranchId").data("selected-value")
            });

            Dropdown.load({
                element: "#AA_AcademicYearId",
                entityType: "AcademicYear",
                defaultText: "-- Select Year --",
                includeDefault: true,
                selectedValue: $("#AA_AcademicYearId").data("selected-value"),
                success: function () { scheduleRefreshFeeStructures(); }
            });

            Dropdown.load({
                element: "#AA_ClassId",
                entityType: "Class",
                defaultText: "-- Select Class --",
                includeDefault: true,
                selectedValue: $("#AA_ClassId").data("selected-value")
            });

            Dropdown.load({
                element: "#AA_SectionId",
                entityType: "Section",
                parentId: $("#AA_ClassId").data("selected-value") || null,
                defaultText: "-- Select Section --",
                includeDefault: true,
                selectedValue: $("#AA_SectionId").data("selected-value")
            });

            Dropdown.load({
                element: "#AA_CourseId",
                entityType: "Course",
                defaultText: "-- Select Course/Grade --",
                includeDefault: true,
                selectedValue: $("#AA_CourseId").data("selected-value"),
                success: function () { scheduleRefreshFeeStructures(); }
            });

            Dropdown.load({
                element: "#AA_BatchId",
                entityType: "Batch",
                parentId: $("#AA_CourseId").data("selected-value") || null,
                defaultText: "-- Select Batch (Optional) --",
                includeDefault: true,
                selectedValue: $("#AA_BatchId").data("selected-value"),
                success: function () { scheduleRefreshFeeStructures(); }
            });

            Dropdown.load({ element: "#AA_Gender", entityType: "Gender", defaultText: "-- Select Gender --", includeDefault: true, selectedValue: $("#AA_Gender").data("selected-value") });
            Dropdown.load({ element: "#AA_BloodGroup", entityType: "BloodGroup", defaultText: "-- Select Blood Group --", includeDefault: true, selectedValue: $("#AA_BloodGroup").data("selected-value") });
            Dropdown.load({ element: "#AA_Category", entityType: "Category", defaultText: "-- Select Category --", includeDefault: true, selectedValue: $("#AA_Category").data("selected-value") });
            Dropdown.load({ element: "#AA_Religion", entityType: "Religion", defaultText: "-- Select Religion --", includeDefault: true, selectedValue: $("#AA_Religion").data("selected-value") });
            Dropdown.load({ element: "#AA_GuardianRelation", entityType: "Relation", defaultText: "-- Select Relation --", includeDefault: true, selectedValue: $("#AA_GuardianRelation").data("selected-value") });
            Dropdown.load({ element: "#AA_Status", entityType: "AdmissionStatus", defaultText: "-- Select Status --", includeDefault: false, selectedValue: $("#AA_Status").data("selected-value") || "Submitted" });

            function scheduleRefreshFeeStructures() {
                clearTimeout(refreshTimer);
                refreshTimer = setTimeout(refreshDependentFeeStructures, 60);
            }

            function scheduleCalculateFee() {
                clearTimeout(calcTimer);
                calcTimer = setTimeout(calculateApplicationFee, 50);
            }

            function refreshDependentFeeStructures() {
                var ay = $("#AA_AcademicYearId").val() || $("#AA_AcademicYearId").data("selected-value") || "";
                var courseId = $("#AA_CourseId").val() || $("#AA_CourseId").data("selected-value") || "";
                var batchId = $("#AA_BatchId").val() || $("#AA_BatchId").data("selected-value") || "";
                var admType = $("#AA_AdmissionType").val() || "New Admission";

                var myMatchSeq = ++matchSeq;

                $.get("/AdmissionApplication/GetDependentFeeStructures", {
                    academicYearId: ay || null,
                    courseId: courseId || null,
                    batchId: batchId || null,
                    admissionType: admType
                }, function (res) {
                    if (myMatchSeq !== matchSeq) return;

                    var $fs = $("#AA_FeeStructureId");
                    var prev = $fs.val();
                    if (!prev && !initialLoadDone) {
                        prev = $fs.attr("data-selected-value") || $fs.data("selected-value") || "";
                    }
                    initialLoadDone = true;

                    var list = (res && res.success && Array.isArray(res.data)) ? res.data : [];
                    $fs.empty();

                    if (list.length > 0) {
                        $fs.append('<option value="">-- Auto-Select Best Match --</option>');
                        var prevMatched = false;
                        list.forEach(function (item) {
                            var isMatch = prev && item.value && prev.toLowerCase() === String(item.value).toLowerCase();
                            if (isMatch) prevMatched = true;
                            $fs.append(
                                $("<option>").val(item.value).text(item.text)
                            );
                        });
                        // Auto-select preserved choice or top priority match
                        $fs.val(prevMatched ? prev : list[0].value);
                    } else {
                        $fs.append('<option value="">-- No Matching Fee Structure --</option>');
                    }

                    scheduleCalculateFee();
                }).fail(function () {
                    if (myMatchSeq !== matchSeq) return;
                    scheduleCalculateFee();
                });
            }

            function calculateApplicationFee() {
                var ay = $("#AA_AcademicYearId").val() || "";
                var courseId = $("#AA_CourseId").val() || "";
                var batchId = $("#AA_BatchId").val() || "";
                var fsId = $("#AA_FeeStructureId").val() || "";
                var discId = $("#AA_DiscountId").val() || "";
                var admType = $("#AA_AdmissionType").val() || "New Admission";
                var instPlan = $("#AA_InstallmentPlan").val() || "Full";
                var reqTransport = $("#AA_RequiresTransport").is(":checked");
                var reqHostel = $("#AA_RequiresHostel").is(":checked");

                var $loading = $("#applicationFeeLoading");
                var $empty = $("#applicationFeeEmpty");
                var $content = $("#applicationFeeBreakdownContent");
                var $badge = $("#applicationFeeMatchedBadge");

                if (!ay && !fsId) {
                    $loading.hide();
                    $content.hide();
                    $badge.hide();
                    $("#applicationFeeEmptyMsg").text("Select Academic Year, Course, and Admission Type to calculate the matching Fee Structure automatically.");
                    $empty.show();
                    return;
                }

                var mySeq = ++calcSeq;
                $empty.hide();
                $loading.show();

                $.get("/AdmissionApplication/CalculateFee", {
                    feeStructureId: fsId || null,
                    academicYearId: ay || null,
                    courseId: courseId || null,
                    batchId: batchId || null,
                    discountId: discId || null,
                    admissionType: admType,
                    requiresTransport: reqTransport,
                    requiresHostel: reqHostel,
                    installmentPlan: instPlan
                }, function (res) {
                    if (mySeq !== calcSeq) return;
                    $loading.hide();

                    var bd = res && res.data;
                    if (res && res.success && bd && Array.isArray(bd.lines)) {
                        // Sync dropdown if user left Auto-Select empty
                        if (!fsId && bd.feeStructureId) {
                            var $fs = $("#AA_FeeStructureId");
                            if ($fs.find("option[value='" + bd.feeStructureId + "']").length > 0) {
                                $fs.val(bd.feeStructureId);
                            }
                        }

                        $("#calcFeeStructureTitle").text(bd.feeStructureName || "Fee Breakdown");
                        $("#calcAdmissionTypeBadge").text(bd.admissionType || admType);
                        $badge.text("Auto-Calculated: " + formatMoney(bd.admissionTimePayable)).show();

                        $("#calcGrossTotal").text(formatMoney(bd.grossAmount));
                        $("#calcDiscountTotal").text("-" + formatMoney(bd.discountAmount));
                        $("#calcTaxTotal").text(formatMoney(bd.taxAmount));
                        $("#calcNetTotal").text(formatMoney(bd.netTotalAmount));
                        $("#calcAdmissionPayable").text(formatMoney(bd.admissionTimePayable));

                        $("#calcFootGross").text(formatMoney(bd.grossAmount));
                        $("#calcFootDiscount").text("-" + formatMoney(bd.discountAmount));
                        $("#calcFootTax").text(formatMoney(bd.taxAmount));
                        $("#calcFootNet").text(formatMoney(bd.netTotalAmount));

                        var $tbody = $("#applicationFeeLinesBody").empty();
                        if (bd.lines.length === 0) {
                            $tbody.append('<tr><td colspan="6" class="text-center text-muted">No applicable fee items found for this selection.</td></tr>');
                        } else {
                            bd.lines.forEach(function (item) {
                                var tags = [];
                                tags.push(item.isMandatory ? "Mandatory" : "Optional");
                                tags.push(item.isAdmissionTime ? "Upfront" : "Later Term");
                                var tr = "<tr>" +
                                    "<td>" + escapeHtml(item.feeHeadName) + "</td>" +
                                    '<td><span class="badge bg-light text-dark border">' + escapeHtml(tags.join(" · ")) + "</span></td>" +
                                    '<td class="text-end">' + formatMoney(item.grossAmount) + "</td>" +
                                    '<td class="text-end text-danger">-' + formatMoney(item.discountAmount) + "</td>" +
                                    '<td class="text-end">' + formatMoney(item.taxAmount) + "</td>" +
                                    '<td class="text-end fw-semibold">' + formatMoney(item.netAmount) + "</td>" +
                                    "</tr>";
                                $tbody.append(tr);
                            });

                            if (bd.lateFeeAmount > 0) {
                                $tbody.append(
                                    '<tr><td>Late Fee</td><td><span class="badge bg-warning-subtle text-dark border">Overdue</span></td>' +
                                    '<td class="text-end">' + formatMoney(bd.lateFeeAmount) + '</td><td class="text-end">-₹0.00</td><td class="text-end">₹0.00</td>' +
                                    '<td class="text-end text-danger fw-semibold">' + formatMoney(bd.lateFeeAmount) + "</td></tr>"
                                );
                            }
                        }

                        var $sched = $("#applicationInstallmentSchedule");
                        if (Array.isArray(bd.installments) && bd.installments.length > 1) {
                            var chips = bd.installments.map(function (inst) {
                                return '<span class="badge bg-white text-dark border me-1 mb-1">' +
                                    escapeHtml(inst.label) + ": <strong>" + formatMoney(inst.amount) + "</strong></span>";
                            }).join("");
                            $sched.html('<strong class="me-1">Schedule:</strong>' + chips).show();
                        } else {
                            $sched.hide().empty();
                        }

                        $empty.hide();
                        $content.show();
                    } else {
                        $content.hide();
                        $badge.hide();
                        $("#applicationFeeEmptyMsg").text((res && res.message) ? res.message : "No active Fee Structure matches the selected Academic Year / Course / Admission Type.");
                        $empty.show();
                    }
                }).fail(function () {
                    if (mySeq !== calcSeq) return;
                    $loading.hide();
                    $content.hide();
                    $badge.hide();
                    $("#applicationFeeEmptyMsg").text("Unable to calculate fee breakdown right now. Please verify the selected Fee Structure.");
                    $empty.show();
                });
            }

            // 3. Cascading events
            $("#AA_ClassId").on("change", function () {
                var classId = $(this).val() || null;
                Dropdown.load({
                    element: "#AA_SectionId",
                    entityType: "Section",
                    parentId: classId,
                    defaultText: "-- Select Section --",
                    includeDefault: true,
                    selectedValue: $("#AA_SectionId").val() || ""
                });
            });

            $("#AA_CourseId").on("change", function () {
                var courseId = $(this).val() || null;
                Dropdown.load({
                    element: "#AA_BatchId",
                    entityType: "Batch",
                    parentId: courseId,
                    defaultText: "-- Select Batch (Optional) --",
                    includeDefault: true,
                    selectedValue: $("#AA_BatchId").val() || "",
                    success: function () { scheduleRefreshFeeStructures(); }
                });
                scheduleRefreshFeeStructures();
            });

            $("#AA_AcademicYearId, #AA_BatchId, #AA_AdmissionType").on("change", function () {
                scheduleRefreshFeeStructures();
            });

            $("#AA_FeeStructureId, #AA_DiscountId, #AA_InstallmentPlan, #AA_RequiresTransport, #AA_RequiresHostel").on("change", function () {
                scheduleCalculateFee();
            });
        }
    };
})(window, jQuery);
