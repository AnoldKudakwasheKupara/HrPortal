// Sidebar drawer, matching the IT Service Management System.

function toggleSidebar() {
    "use strict";

    var sidebar = document.getElementById("sidebar");
    var overlay = document.getElementById("sidebarOverlay");

    if (!sidebar || !overlay) {
        return;
    }

    sidebar.classList.toggle("active");

    if (sidebar.classList.contains("active")) {
        overlay.classList.add("active");
        document.body.style.overflow = "hidden";
    } else {
        overlay.classList.remove("active");
        document.body.style.overflow = "";
    }
}

document.addEventListener("keydown", function (event) {
    "use strict";

    var link = document.querySelector("[data-search-link]");
    var typing = /^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement && document.activeElement.tagName) ||
        (document.activeElement && document.activeElement.isContentEditable);

    if (link && event.key === "/" && !typing && !event.ctrlKey && !event.metaKey && !event.altKey) {
        event.preventDefault();
        window.location.href = link.href;
    }
});

document.addEventListener("click", function (event) {
    "use strict";

    var sheet = document.getElementById("account-sheet");

    if (sheet && event.target.closest("[data-account-open]")) {
        sheet.showModal();
        return;
    }

    if (sheet && (event.target.closest("[data-account-close]") || event.target === sheet)) {
        sheet.close();
        return;
    }

    var back = event.target.closest("[data-back]");

    if (!back) {
        return;
    }

    var cameHere = false;

    try {
        cameHere = document.referrer !== "" && new URL(document.referrer).origin === window.location.origin;
    } catch (ignored) {
        cameHere = false;
    }

    if (cameHere && window.history.length > 1) {
        window.history.back();
    } else {
        window.location.href = back.getAttribute("data-fallback") || "/";
    }
});

function closeSidebar() {
    "use strict";

    var sidebar = document.getElementById("sidebar");
    var overlay = document.getElementById("sidebarOverlay");

    if (!sidebar || !overlay) {
        return;
    }

    sidebar.classList.remove("active");
    overlay.classList.remove("active");
    document.body.style.overflow = "";
}

(function () {
    "use strict";

    var KEY = "sidebarScroll";

    var nav = document.getElementById("sidebarNav");

    if (!nav) {
        return;
    }

    function remember(value) {
        try {
            window.sessionStorage.setItem(KEY, value);
        } catch (e) {
        }
    }

    function remembered() {
        try {
            return parseInt(window.sessionStorage.getItem(KEY), 10);
        } catch (e) {
            return NaN;
        }
    }

    var saved = remembered();

    if (!isNaN(saved)) {
        nav.scrollTop = saved;
    }

    var current = nav.querySelector(".nav-item.active");

    if (current) {
        var navBox = nav.getBoundingClientRect();
        var itemBox = current.getBoundingClientRect();

        if (itemBox.top < navBox.top || itemBox.bottom > navBox.bottom) {
            nav.scrollTop += (itemBox.top - navBox.top) -
                (nav.clientHeight - itemBox.height) / 2;
        }
    }

    var pending = null;

    nav.addEventListener("scroll", function () {
        if (pending !== null) {
            window.clearTimeout(pending);
        }

        pending = window.setTimeout(function () {
            pending = null;
            remember(nav.scrollTop);
        }, 120);
    });

    nav.addEventListener("click", function (event) {
        if (event.target.closest(".nav-item")) {
            remember(nav.scrollTop);
            closeSidebar();
        }
    });
})();
