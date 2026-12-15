(function () {
    if (!window.signalR) return;

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/staff-cases')
        .withAutomaticReconnect()
        .build();

    const toast = document.getElementById('live-update-toast');

    function showToast(message) {
        if (!toast) return;
        toast.textContent = message;
        toast.classList.remove('d-none');
    }

    connection.on('newCase', function (payload) {
        showToast(`New case ${payload.caseNumber} (${payload.category}).`);
        if (document.getElementById('cases-table')) window.location.reload();
    });

    connection.on('caseUpdated', function (payload) {
        showToast(`Case ${payload.caseNumber} updated to ${payload.status}.`);
    });

    connection.on('appointmentChanged', function () {
        if (document.getElementById('appointment-calendar')) window.location.reload();
    });

    connection.on('dashboardRefresh', function () {
        if (document.getElementById('dashboard-kpis')) window.location.reload();
    });

    connection.start().catch(function () { /* offline hub is non-fatal */ });
})();