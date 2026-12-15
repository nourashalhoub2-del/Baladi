(function () {
    if (!window.signalR) return;

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/reports')
        .withAutomaticReconnect()
        .build();

    const toast = document.getElementById('live-update-toast');

    connection.on('appointmentChanged', function () {
        if (document.getElementById('appointment-calendar')) window.location.reload();
    });

    connection.on('reportStatusChanged', function (payload) {
        const row = document.querySelector(`[data-report-id="${payload.reportId}"]`);
        if (row) {
            const badge = row.querySelector('[data-status-badge]');
            if (badge) badge.textContent = payload.status.replace(/([A-Z])/g, ' $1').trim();
            row.dataset.reportVersion = payload.version;
        }

        if (toast) {
            toast.textContent = `Case ${payload.caseNumber} status updated to ${payload.status}.`;
            toast.classList.remove('d-none');
        } else if (window.location.pathname.toLowerCase().includes('/reports/details')) {
            window.location.reload();
        }
    });

    connection.start().catch(function () { /* offline hub is non-fatal */ });
})();