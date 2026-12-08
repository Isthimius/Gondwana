/* Shared portal theme. System mode requires no JavaScript or storage. */
(() => {
    'use strict';
    const key = 'gondwana.portal.theme';
    const root = document.documentElement;
    const valid = new Set(['system', 'light', 'dark']);

    function stored() {
        try {
            const value = localStorage.getItem(key);
            return valid.has(value) ? value : 'system';
        } catch {
            return 'system';
        }
    }

    function apply(value) {
        const choice = valid.has(value) ? value : 'system';
        if (choice === 'system') {
            root.removeAttribute('data-theme');
        } else {
            root.dataset.theme = choice;
        }
        return choice;
    }

    let choice = apply(stored());

    document.addEventListener('DOMContentLoaded', () => {
        const select = document.querySelector('[data-theme-choice]');
        if (!select) {
            return;
        }
        select.value = choice;
        select.parentElement.hidden = false;
        select.addEventListener('change', () => {
            choice = apply(select.value);
            try {
                localStorage.setItem(key, choice);
            } catch {
                // The current page can still use the selected theme.
            }
        });
        window.addEventListener('storage', (event) => {
            if (event.key === key || event.key === null) {
                choice = apply(stored());
                select.value = choice;
            }
        });
    });
})();
