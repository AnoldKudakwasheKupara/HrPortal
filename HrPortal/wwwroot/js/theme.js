(function () {
    "use strict";

    var key = "portal-theme";
    var root = document.documentElement;

    function read() {
        try {
            return window.localStorage.getItem(key);
        } catch (e) {
            return null;
        }
    }

    function save(theme) {
        try {
            window.localStorage.setItem(key, theme);
        } catch (e) {
            return;
        }
    }

    function apply(theme) {
        var dark = theme === "dark";

        root.setAttribute("data-theme", dark ? "dark" : "light");
        root.setAttribute("data-bs-theme", dark ? "dark" : "light");
    }

    function isDark() {
        return root.getAttribute("data-theme") === "dark";
    }

    apply(read());

    var sizeKey = "portal-text-size";
    var sizes = ["normal", "large", "larger"];

    function readSize() {
        try {
            var size = window.localStorage.getItem(sizeKey);

            return sizes.indexOf(size) >= 0 ? size : "normal";
        } catch (e) {
            return "normal";
        }
    }

    function applySize(size) {
        if (size === "normal") {
            root.removeAttribute("data-text-size");
        } else {
            root.setAttribute("data-text-size", size);
        }
    }

    applySize(readSize());

    document.addEventListener("DOMContentLoaded", function () {
        var sizeButtons = Array.prototype.slice.call(
            document.querySelectorAll("[data-text-size-option]"));

        function markSize(current) {
            sizeButtons.forEach(function (button) {
                button.setAttribute("aria-pressed",
                    button.getAttribute("data-text-size-option") === current ? "true" : "false");
            });
        }

        markSize(readSize());

        sizeButtons.forEach(function (button) {
            button.addEventListener("click", function () {
                var size = button.getAttribute("data-text-size-option");

                applySize(size);
                markSize(size);

                try {
                    window.localStorage.setItem(sizeKey, size);
                } catch (e) {
                    return;
                }
            });
        });
    });

    document.addEventListener("DOMContentLoaded", function () {
        var buttons = Array.prototype.slice.call(
            document.querySelectorAll("#themeToggle, [data-theme-toggle]"));

        if (!buttons.length) {
            return;
        }

        function describe() {
            var label = isDark() ? "Switch to light theme" : "Switch to dark theme";

            buttons.forEach(function (button) {
                var text = button.querySelector("[data-theme-label]");

                if (text) {
                    text.textContent = isDark() ? "Light mode" : "Dark mode";
                } else {
                    button.setAttribute("aria-label", label);
                    button.setAttribute("title", label);
                }
            });
        }

        describe();

        buttons.forEach(function (button) {
            button.addEventListener("click", function () {
                var next = isDark() ? "light" : "dark";

                apply(next);
                save(next);
                describe();
            });
        });
    });
}());
