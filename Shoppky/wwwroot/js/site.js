// Shoppky site script. Pages work without it; this adds in-place compare toggling,
// confirmations, image fallbacks and auto-submitting sort menus.
// The Content-Security-Policy forbids inline scripts, so all behaviour lives here.
(function () {
    'use strict';

    // ---- Toasts ----
    function toast(message, isError) {
        var area = document.getElementById('toast-area');
        if (!area) return;
        var el = document.createElement('div');
        el.className = 'site-toast' + (isError ? ' site-toast-error' : '');
        el.textContent = message;
        area.appendChild(el);
        setTimeout(function () { el.classList.add('hide'); }, 2800);
        setTimeout(function () { el.remove(); }, 3300);
    }

    // ---- Broken product images fall back to a placeholder ----
    document.addEventListener('error', function (e) {
        var img = e.target;
        if (img && img.tagName === 'IMG' && img.dataset.fallback && !img.dataset.fellBack) {
            img.dataset.fellBack = '1';
            img.src = img.dataset.fallback;
            // The fallback is a full-bleed illustration, not a product photo on white.
            if (img.parentElement && img.parentElement.classList.contains('has-photo')) {
                img.parentElement.classList.replace('has-photo', 'is-art');
            }
        }
    }, true);

    // ---- Confirm before destructive actions: data-confirm on a form or its submit button ----
    document.addEventListener('submit', function (e) {
        var form = e.target;
        var submitter = e.submitter;
        var message = (submitter && submitter.dataset.confirm) || form.dataset.confirm;
        if (message && !window.confirm(message)) {
            e.preventDefault();
            e.stopImmediatePropagation();
        }
    }, true);

    // ---- Sort menus submit on change ----
    document.querySelectorAll('select[data-autosubmit]').forEach(function (select) {
        select.addEventListener('change', function () { select.form.submit(); });
    });

    // ---- Compare toggle without a page reload ----
    function updateCompareBadge(count) {
        var badge = document.getElementById('compare-count');
        if (!badge) return;
        badge.textContent = count;
        badge.hidden = count === 0;
    }

    function setCompareState(id, inCompare) {
        document.querySelectorAll('form.js-compare').forEach(function (form) {
            if (form.elements.id.value !== String(id)) return;
            var button = form.querySelector('button');
            form.action = inCompare ? form.dataset.removeUrl : form.dataset.addUrl;
            button.textContent = inCompare ? '✓ In compare' : '+ Compare';
            button.setAttribute('aria-pressed', inCompare ? 'true' : 'false');
            button.classList.toggle('btn-secondary', inCompare);
            button.classList.toggle('btn-outline-secondary', !inCompare);
        });
    }

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!form.classList.contains('js-compare') || e.defaultPrevented) return;
        e.preventDefault();

        var button = form.querySelector('button');
        var id = form.elements.id.value;
        var adding = form.action.indexOf(form.dataset.addUrl) !== -1;
        button.disabled = true;

        fetch(form.action, {
            method: 'POST',
            body: new FormData(form),
            headers: { 'X-Requested-With': 'XMLHttpRequest' },
            credentials: 'same-origin'
        })
            .then(function (res) {
                return res.json().catch(function () { return { ok: false, message: 'Something went wrong. Please reload the page.' }; });
            })
            .then(function (data) {
                if (typeof data.count === 'number') updateCompareBadge(data.count);
                if (data.ok) {
                    setCompareState(id, adding);
                    toast(adding ? 'Added to compare (' + data.count + ')' : 'Removed from compare');
                } else {
                    toast(data.message || 'Could not update compare list.', true);
                }
            })
            .catch(function () { toast('Network error. Please try again.', true); })
            .finally(function () { button.disabled = false; });
    });

    // ---- Price history chart: crosshair + tooltip on hover, arrow keys when focused ----
    document.querySelectorAll('[data-price-chart]').forEach(function (chart) {
        var svg = chart.querySelector('svg[data-points]');
        var tip = chart.querySelector('.chart-tooltip');
        var hover = svg && svg.querySelector('.chart-hover');
        if (!svg || !tip || !hover) return;

        var points;
        try { points = JSON.parse(svg.dataset.points); } catch (e) { return; }
        if (!points.length) return;

        var line = hover.querySelector('line');
        var dot = hover.querySelector('circle');
        var tipValue = tip.querySelector('.chart-tooltip-value');
        var tipDate = tip.querySelector('.chart-tooltip-date');
        var current = -1;

        function show(i) {
            i = Math.max(0, Math.min(points.length - 1, i));
            current = i;
            var p = points[i]; // [x %, y px | null, date, price | null]
            line.setAttribute('x1', p[0] + '%');
            line.setAttribute('x2', p[0] + '%');
            dot.style.display = p[1] === null ? 'none' : '';
            if (p[1] !== null) {
                dot.setAttribute('cx', p[0] + '%');
                dot.setAttribute('cy', p[1]);
            }
            tipValue.textContent = p[3] === null ? 'Out of stock everywhere' : p[3];
            tipDate.textContent = p[2];
            chart.classList.add('is-active');
            tip.hidden = false;

            // Keep the tooltip inside the chart box.
            var width = svg.getBoundingClientRect().width;
            var half = tip.offsetWidth / 2;
            var x = Math.max(half, Math.min(width - half, width * p[0] / 100));
            tip.style.left = x + 'px';
            tip.style.top = (p[1] === null ? 8 : Math.max(0, p[1] - tip.offsetHeight - 14)) + 'px';
        }

        function hide() {
            current = -1;
            chart.classList.remove('is-active');
            tip.hidden = true;
        }

        function nearest(clientX) {
            var rect = svg.getBoundingClientRect();
            var pct = (clientX - rect.left) / rect.width * 100;
            var best = 0;
            for (var i = 1; i < points.length; i++) {
                if (Math.abs(points[i][0] - pct) < Math.abs(points[best][0] - pct)) best = i;
            }
            return best;
        }

        svg.addEventListener('pointermove', function (e) { show(nearest(e.clientX)); });
        svg.addEventListener('pointerleave', function () { if (document.activeElement !== svg) hide(); });
        svg.addEventListener('focus', function () { show(points.length - 1); });
        svg.addEventListener('blur', hide);
        svg.addEventListener('keydown', function (e) {
            var step = { ArrowLeft: -1, ArrowRight: 1, PageUp: -7, PageDown: 7 }[e.key];
            if (step) { show((current < 0 ? points.length - 1 : current) + step); e.preventDefault(); }
            else if (e.key === 'Home') { show(0); e.preventDefault(); }
            else if (e.key === 'End') { show(points.length - 1); e.preventDefault(); }
            else if (e.key === 'Escape') { hide(); }
        });
    });

    // ---- Admin: preview a chosen product image before uploading ----
    var imageInput = document.getElementById('imageFile');
    var imagePreview = document.getElementById('image-preview');
    if (imageInput && imagePreview) {
        imageInput.addEventListener('change', function () {
            var file = imageInput.files && imageInput.files[0];
            if (!file) return;
            imagePreview.src = URL.createObjectURL(file);
            imagePreview.hidden = false;
        });
    }

    // ---- Compare page: show only rows that differ ----
    var diffToggle = document.getElementById('diff-only');
    var compareTable = document.getElementById('compare-table');
    if (diffToggle && compareTable) {
        diffToggle.addEventListener('change', function () {
            compareTable.classList.toggle('diff-only', diffToggle.checked);
        });
    }
})();
