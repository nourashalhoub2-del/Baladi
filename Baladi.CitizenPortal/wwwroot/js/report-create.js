(() => {
    const form = document.getElementById('report-form');
    const button = form.querySelector('button[type="submit"]');
    let submitting = false;

    form.addEventListener('submit', event => {
        if (submitting) {
            event.preventDefault();
            return;
        }
        if (event.defaultPrevented || !form.checkValidity()
            || (window.jQuery && !window.jQuery(form).valid())) {
            return;
        }
        submitting = true;
        button.disabled = true;
        button.textContent = 'Submitting…';
    });

    // Restore the button when the browser brings this form back from its page cache.
    window.addEventListener('pageshow', () => {
        submitting = false;
        button.disabled = false;
        button.textContent = 'Submit Report';
    });
})();
