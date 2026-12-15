(function () {
    var btn = document.getElementById("baladiSidebarToggle");
    var sidebar = document.getElementById("baladiSidebar");
    if (!btn || !sidebar) return;
    btn.addEventListener("click", function () {
        sidebar.classList.toggle("open");
    });
})();