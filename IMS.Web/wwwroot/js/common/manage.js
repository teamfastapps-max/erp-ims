(function (window, $) {
    'use strict';

    var IMSManage = {
        /**
         * Initializes clear-search buttons inside .ims-search containers.
         * Supports both live DataTables filtering and GET form reset/submit.
         */
        initSearchClear: function () {
            document.querySelectorAll('.ims-search, .master-search-box').forEach(function (wrap) {
                var input = wrap.querySelector('input');
                var clearBtn = wrap.querySelector('.ims-search-clear');
                if (!input || !clearBtn || input.dataset.imsClearBound === '1') return;
                input.dataset.imsClearBound = '1';

                function sync() {
                    if ((input.value || '').length > 0) {
                        wrap.classList.add('has-value');
                    } else {
                        wrap.classList.remove('has-value');
                    }
                }

                sync();
                input.addEventListener('input', sync);
                input.addEventListener('change', sync);

                clearBtn.addEventListener('click', function (e) {
                    e.preventDefault();
                    input.value = '';
                    sync();
                    input.dispatchEvent(new Event('input', { bubbles: true }));
                    input.dispatchEvent(new Event('change', { bubbles: true }));
                    if (window.jQuery) {
                        $(input).trigger('input').trigger('keyup');
                    }

                    // If attached to a GET filter form with auto-submit flag, submit cleanly
                    var submitOnClear = input.dataset.submitOnClear === 'true';
                    if (submitOnClear) {
                        var form = input.closest('form');
                        if (form) {
                            form.submit();
                            return;
                        }
                    }
                    input.focus();
                });
            });
        },

        /**
         * Initializes DataTable with our clean toolbar search, rows selector, and 1 - N of M pagination.
         */
        initTable: function (selector, opts) {
            opts = opts || {};
            var tableEl = typeof selector === 'string' ? document.querySelector(selector) : selector;
            if (!tableEl || !$.fn.DataTable) return null;

            var cardEl = tableEl.closest('.ims-card');
            var footerEl = cardEl ? cardEl.querySelector('.ims-foot[data-ims-dt-footer="1"]') : null;
            if (!footerEl && cardEl) {
                footerEl = document.createElement('div');
                footerEl.className = 'ims-foot';
                footerEl.setAttribute('data-ims-dt-footer', '1');
                cardEl.appendChild(footerEl);
            }

            var pageLength = opts.pageLength || 10;
            var dt = $(tableEl).DataTable(Object.assign({
                pageLength: pageLength,
                pagingType: 'simple_numbers',
                ordering: true,
                searching: true,
                info: false,
                lengthChange: false,
                language: {
                    zeroRecords: opts.emptyText || 'No records found.'
                },
                dom: 'rt'
            }, opts.dtOptions || {}));

            function buildPageList(cur, total) {
                if (total <= 7) {
                    var all = [];
                    for (var i = 1; i <= total; i++) all.push(i);
                    return all;
                }
                var pages = [1];
                if (cur > 3) pages.push('...');
                var s = Math.max(2, cur - 1), e = Math.min(total - 1, cur + 1);
                for (var p = s; p <= e; p++) pages.push(p);
                if (cur < total - 2) pages.push('...');
                pages.push(total);
                return pages;
            }

            function renderFooter() {
                if (!footerEl) return;
                var info = dt.page.info();
                var total = info.recordsDisplay || 0;
                var start = total === 0 ? 0 : info.start + 1;
                var end = total === 0 ? 0 : info.end;
                var currentPage = (info.page || 0) + 1;
                var totalPages = Math.max(1, info.pages || 1);

                var prevSvg = '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="15 18 9 12 15 6"></polyline></svg>';
                var nextSvg = '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="9 18 15 12 9 6"></polyline></svg>';

                var html = '<span class="ims-foot-info">' + start + ' - ' + end + ' of ' + total + '</span>';
                html += '<div class="ims-pager">';
                html += '<button type="button" class="ims-page-btn is-nav" data-page="prev"' + (currentPage <= 1 ? ' disabled' : '') + ' aria-label="Previous page">' + prevSvg + '</button>';

                buildPageList(currentPage, totalPages).forEach(function (item) {
                    if (item === '...') {
                        html += '<span class="ims-page-ellipsis">…</span>';
                    } else {
                        html += '<button type="button" class="ims-page-btn' + (item === currentPage ? ' active' : '') + '" data-page="' + (item - 1) + '">' + item + '</button>';
                    }
                });

                html += '<button type="button" class="ims-page-btn is-nav" data-page="next"' + (currentPage >= totalPages ? ' disabled' : '') + ' aria-label="Next page">' + nextSvg + '</button>';
                html += '</div>';

                footerEl.innerHTML = html;
            }

            if (footerEl) {
                footerEl.addEventListener('click', function (e) {
                    var btn = e.target.closest('button[data-page]');
                    if (!btn || btn.disabled) return;
                    var p = btn.getAttribute('data-page');
                    if (p === 'prev') dt.page('previous').draw('page');
                    else if (p === 'next') dt.page('next').draw('page');
                    else dt.page(parseInt(p, 10)).draw('page');
                });
                $(tableEl).on('draw.dt', renderFooter);
                renderFooter();
            }

            if (opts.searchInput) {
                var searchEl = typeof opts.searchInput === 'string' ? document.querySelector(opts.searchInput) : opts.searchInput;
                if (searchEl) {
                    var applySearch = function () {
                        dt.search(searchEl.value || '').draw();
                    };
                    searchEl.addEventListener('input', applySearch);
                    if (searchEl.value) applySearch();
                }
            }

            if (opts.rowsSelect) {
                var rowsEl = typeof opts.rowsSelect === 'string' ? document.querySelector(opts.rowsSelect) : opts.rowsSelect;
                if (rowsEl) {
                    rowsEl.addEventListener('change', function () {
                        dt.page.len(parseInt(rowsEl.value, 10) || 10).draw();
                    });
                }
            }

            return dt;
        },

        /**
         * Syncs status select color pills on student directory rows.
         */
        initStatusSelects: function () {
            document.querySelectorAll('.ims-status-select').forEach(function (sel) {
                function updateTone() {
                    var v = (sel.value || '').toLowerCase();
                    sel.classList.remove('is-active', 'is-inactive');
                    if (v === 'active') sel.classList.add('is-active');
                    else if (v) sel.classList.add('is-inactive');
                }
                updateTone();
                sel.addEventListener('change', updateTone);
            });
        }
    };

    window.IMSManage = IMSManage;

    document.addEventListener('DOMContentLoaded', function () {
        IMSManage.initSearchClear();
        IMSManage.initStatusSelects();
    });
})(window, window.jQuery);
