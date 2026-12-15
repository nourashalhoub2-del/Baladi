(function () {
    var toggle = document.getElementById('citizenSidebarToggle');
    var sidebar = document.getElementById('citizenSidebar');
    if (toggle && sidebar) {
        toggle.addEventListener('click', function () {
            sidebar.classList.toggle('open');
        });
    }
})();