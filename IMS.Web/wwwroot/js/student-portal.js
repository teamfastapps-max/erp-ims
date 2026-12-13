/* ==========================================================================
   ERP-IMS: Student & Guardian Portal Client Scripts (Area: StudentPortal)
   ========================================================================== */

(function ($) {
    'use strict';

    // 1. Multi-Ward / Sibling Switcher
    window.switchActiveStudent = function (studentId) {
        if (!studentId) return;

        var form = document.getElementById('switchWardForm');
        if (form) {
            document.getElementById('switchStudentIdInput').value = studentId;
            form.submit();
        } else {
            // Fallback via AJAX
            var token = $('input[name="__RequestVerificationToken"]').first().val();
            $.ajax({
                url: '/StudentPortal/Auth/SwitchStudent',
                type: 'POST',
                data: {
                    __RequestVerificationToken: token,
                    studentId: studentId
                },
                success: function () {
                    window.location.reload();
                },
                error: function (xhr) {
                    if (window.IMSAlert) IMSAlert.handleAjaxError(xhr);
                }
            });
        }
    };

    // 2. Homework / Home Task Submission Modal Handler
    window.openHomeworkModal = function (taskId, title, maxMarks) {
        $('#hwTaskId').val(taskId);
        $('#hwTaskTitle').text(title);
        $('#hwMaxMarks').text(maxMarks ? 'Max Marks: ' + maxMarks : '');
        $('#hwContent').val('');
        $('#hwAttachmentUrl').val('');
        var modalEl = document.getElementById('homeworkSubmitModal');
        if (modalEl) {
            var modal = new bootstrap.Modal(modalEl);
            modal.show();
        }
    };

    window.submitHomeworkAjax = function () {
        var taskId = $('#hwTaskId').val();
        var content = $('#hwContent').val();
        var attachmentUrl = $('#hwAttachmentUrl').val();

        if (!content && !attachmentUrl) {
            if (window.IMSAlert) IMSAlert.warning('Please enter submission details or an attachment link.');
            return;
        }

        var btn = $('#btnSubmitHw');
        btn.prop('disabled', true).text('Submitting...');

        var token = $('input[name="__RequestVerificationToken"]').first().val();

        $.ajax({
            url: '/StudentPortal/Tasks/SubmitHomeTask',
            type: 'POST',
            data: {
                __RequestVerificationToken: token,
                taskId: taskId,
                content: content,
                attachmentUrl: attachmentUrl
            },
            success: function (res) {
                btn.prop('disabled', false).text('Submit Task');
                if (res && res.success) {
                    if (window.IMSAlert) IMSAlert.success(res.message || 'Home task submitted successfully.');
                    var modalEl = document.getElementById('homeworkSubmitModal');
                    if (modalEl) {
                        bootstrap.Modal.getInstance(modalEl)?.hide();
                    }
                    setTimeout(function () { location.reload(); }, 600);
                } else {
                    if (window.IMSAlert) IMSAlert.handleResponse(res, '');
                }
            },
            error: function (xhr) {
                btn.prop('disabled', false).text('Submit Task');
                if (window.IMSAlert) IMSAlert.handleAjaxError(xhr);
            }
        });
    };

    // 3. Print Helper
    window.printDocument = function () {
        window.print();
    };

    // 4. Collapsible Sidebar & Mobile Drawer
    $(function () {
        var STORAGE_COLLAPSE_KEY = 'ims_portal_sidebar_collapsed';
        var STORAGE_SCROLL_KEY = 'ims_portal_sidebar_scroll';
        var $body = $('body');
        var $sidebar = $('#portalSidebar');
        var $toggleBtn = $('#portalSidebarToggle');
        var $backdrop = $('#portalBackdrop');

        function isDesktop() {
            return window.innerWidth >= 992;
        }

        // Restore desktop collapsed preference
        if (isDesktop() && localStorage.getItem(STORAGE_COLLAPSE_KEY) === '1') {
            $body.addClass('portal-sidebar-collapsed');
        }

        // Restore sidebar scroll position
        if ($sidebar.length) {
            var savedScroll = sessionStorage.getItem(STORAGE_SCROLL_KEY);
            if (savedScroll !== null) {
                $sidebar.scrollTop(parseInt(savedScroll, 10) || 0);
            }
            $sidebar.on('scroll', function () {
                sessionStorage.setItem(STORAGE_SCROLL_KEY, String($sidebar.scrollTop()));
            });
        }

        // Hamburger toggle: desktop collapses to rail, mobile/tablet slides drawer
        $toggleBtn.on('click', function () {
            if (isDesktop()) {
                $body.toggleClass('portal-sidebar-collapsed');
                localStorage.setItem(STORAGE_COLLAPSE_KEY, $body.hasClass('portal-sidebar-collapsed') ? '1' : '0');
            } else {
                $body.toggleClass('portal-sidebar-open');
            }
        });

        // Clicking backdrop or any leaf nav link on mobile closes the drawer
        $backdrop.on('click', function () {
            $body.removeClass('portal-sidebar-open');
        });

        $sidebar.on('click', 'a.portal-nav-link', function () {
            if (!isDesktop()) {
                $body.removeClass('portal-sidebar-open');
            }
        });

        // In desktop collapsed icon-rail mode, clicking a collapsible group icon expands the sidebar and opens that menu
        $sidebar.on('click', '.portal-menu-toggle', function () {
            if (isDesktop() && $body.hasClass('portal-sidebar-collapsed')) {
                $body.removeClass('portal-sidebar-collapsed');
                localStorage.setItem(STORAGE_COLLAPSE_KEY, '0');
                var targetSelector = $(this).attr('data-bs-target');
                if (targetSelector) {
                    var targetEl = document.querySelector(targetSelector);
                    if (targetEl && !targetEl.classList.contains('show')) {
                        bootstrap.Collapse.getOrCreateInstance(targetEl).show();
                    }
                }
            }
        });

        $(window).on('resize', function () {
            if (isDesktop()) {
                $body.removeClass('portal-sidebar-open');
            }
        });
    });

})(jQuery);
