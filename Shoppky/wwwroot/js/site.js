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

    // ---- Compare page: show only rows that differ ----
    var diffToggle = document.getElementById('diff-only');
    var compareTable = document.getElementById('compare-table');
    if (diffToggle && compareTable) {
        diffToggle.addEventListener('change', function () {
            compareTable.classList.toggle('diff-only', diffToggle.checked);
        });
    }
})();
