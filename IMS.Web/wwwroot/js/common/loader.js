/* ==========================================================================
   Global IMS Loader Utility (Page loader, Button spinner & Table skeleton)
   ========================================================================== */
(function () {
    "use strict";

    var pageDelayTimer = null;

    // Routes known to involve external API lookups or heavy server work
    var SLOW_ROUTE_PATTERNS = [
        { pattern: /^\/Teachers(\/|$)/i, label: "Loading teachers…" },
        { pattern: /^\/TeacherAttendance(\/|$)/i, label: "Loading teacher attendance…" },
        { pattern: /^\/AcademicDelivery\/Reports(\/|$)/i, label: "Generating reports…" },
        { pattern: /^\/DataBackup(\/|$)/i, label: "Loading data backup…" }
    ];

    function getEl(id) {
        return document.getElementById(id);
    }

    function showPage(text) {
        var ov = getEl("imsPageLoader");
        var txt = getEl("imsPageLoaderText");
        if (txt) txt.textContent = text || "Loading…";
        if (ov) ov.classList.add("on");
    }

    function hidePage() {
        clearTimeout(pageDelayTimer);
        pageDelayTimer = null;
        var ov = getEl("imsPageLoader");
        if (ov) ov.classList.remove("on");
    }

    function resolveEl(target) {
        if (!target) return null;
        if (typeof target === "string") return document.querySelector(target);
        if (target.jquery) return target[0] || null;
        return target;
    }

    function buttonStart(target, loadingText) {
        var btn = resolveEl(target);
        if (!btn) return;
        if (!btn.dataset.imsOrigHtml) {
            btn.dataset.imsOrigHtml = btn.innerHTML;
        }
        btn.classList.add("ims-btn-loading");
        btn.setAttribute("aria-disabled", "true");
        btn.disabled = true;
        var label = loadingText || btn.getAttribute("data-loading-text") || "Please wait…";
        btn.innerHTML = '<span class="ims-spin" aria-hidden="true"></span><span>' + escapeHtml(label) + '</span>';
    }

    function buttonStop(target) {
        var btn = resolveEl(target);
        if (!btn) return;
        if (btn.dataset.imsOrigHtml) {
            btn.innerHTML = btn.dataset.imsOrigHtml;
            delete btn.dataset.imsOrigHtml;
        }
        btn.classList.remove("ims-btn-loading");
        btn.removeAttribute("aria-disabled");
        btn.disabled = false;
    }

    function tableSkeleton(tbodyTarget, colCount, rowCount) {
        var tbody = resolveEl(tbodyTarget);
        if (!tbody) return;
        var cols = Math.max(1, colCount || 4);
        var rows = Math.max(1, rowCount || 5);
        var widths = [140, 88, 120, 96, 72, 110];
        var html = "";
        for (var r = 0; r < rows; r++) {
            html += '<tr class="ims-skel-row">';
            for (var c = 0; c < cols; c++) {
                var isLast = c === cols - 1 && cols > 2;
                var w = isLast ? 56 : widths[(r + c) % widths.length];
                var cls = isLast ? "ims-sk pill" : "ims-sk";
                html += '<td><span class="' + cls + '" style="width:' + w + 'px"></span></td>';
            }
            html += "</tr>";
        }
        tbody.setAttribute("aria-busy", "true");
        tbody.innerHTML = html;
    }

    function clearTableSkeleton(tbodyTarget) {
        var tbody = resolveEl(tbodyTarget);
        if (!tbody) return;
        tbody.removeAttribute("aria-busy");
        tbody.querySelectorAll("tr.ims-skel-row").forEach(function (tr) {
            tr.remove();
        });
    }

    function escapeHtml(str) {
        return String(str)
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;");
    }

    function matchSlowRoute(pathname) {
        if (!pathname) return null;
        for (var i = 0; i < SLOW_ROUTE_PATTERNS.length; i++) {
            if (SLOW_ROUTE_PATTERNS[i].pattern.test(pathname)) {
                return SLOW_ROUTE_PATTERNS[i].label;
            }
        }
        return null;
    }

    function scheduleNavigationLoader(urlPath, explicitLabel) {
        clearTimeout(pageDelayTimer);

        var slowLabel = explicitLabel || matchSlowRoute(urlPath);
        if (slowLabel) {
            showPage(slowLabel);
            return;
        }

        // Fast pages finish within 350ms without flashing an overlay;
        // slower pages automatically display the centered page loader.
        pageDelayTimer = setTimeout(function () {
            showPage("Loading…");
        }, 350);
    }

    document.addEventListener("click", function (e) {
        if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) {
            return;
        }
        var link = e.target.closest("a");
        if (!link) return;

        var href = link.getAttribute("href");
        if (!href || href === "#" || href.indexOf("javascript:") === 0) return;
        if (link.hasAttribute("download") || link.getAttribute("data-no-loader") === "true") return;
        if (link.getAttribute("data-bs-toggle")) return;

        var targetAttr = (link.getAttribute("target") || "").toLowerCase();
        if (targetAttr && targetAttr !== "_self") return;

        try {
            var parsed = new URL(link.href, window.location.href);
            if (parsed.origin !== window.location.origin) return;
            if (parsed.pathname === window.location.pathname && parsed.search === window.location.search && parsed.hash) return;

            var explicitLabel = link.getAttribute("data-page-loader");
            scheduleNavigationLoader(parsed.pathname, explicitLabel && explicitLabel !== "true" ? explicitLabel : (explicitLabel === "true" ? "Loading…" : null));
        } catch (err) { }
    });

    document.addEventListener("submit", function (e) {
        if (e.defaultPrevented) return;
        var form = e.target;
        if (!form || form.tagName !== "FORM") return;
        if (form.getAttribute("data-no-loader") === "true") return;

        // Defer check until after all synchronous bubble handlers (e.g. jQuery AJAX validators)
        // have had a chance to call e.preventDefault().
        setTimeout(function () {
            if (e.defaultPrevented) return;

            var method = (form.getAttribute("method") || "get").toLowerCase();
            var explicitLabel = form.getAttribute("data-page-loader");
            var actionAttr = form.getAttribute("action") || window.location.pathname;

            if (method === "get" || explicitLabel) {
                try {
                    var parsed = new URL(actionAttr, window.location.href);
                    var label = explicitLabel && explicitLabel !== "true" ? explicitLabel : (explicitLabel === "true" ? "Loading…" : null);
                    scheduleNavigationLoader(parsed.pathname, label);
                } catch (err) { }
            }
        }, 0);
    });

    window.addEventListener("pageshow", hidePage);
    document.addEventListener("DOMContentLoaded", hidePage);

    window.IMSLoader = {
        showPage: showPage,
        hidePage: hidePage,
        buttonStart: buttonStart,
        buttonStop: buttonStop,
        tableSkeleton: tableSkeleton,
        clearTableSkeleton: clearTableSkeleton
    };
})();
