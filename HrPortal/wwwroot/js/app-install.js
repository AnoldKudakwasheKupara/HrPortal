(function () {
    "use strict";

    var DISMISSED = "install-banner-dismissed";
    var deferred = null;

    function installed() {
        return window.matchMedia("(display-mode: standalone)").matches || window.navigator.standalone === true;
    }

    function onIphone() {
        var ua = window.navigator.userAgent;
        var ipad = /Macintosh/.test(ua) && navigator.maxTouchPoints > 1;

        return /iPhone|iPad|iPod/.test(ua) || ipad;
    }

    function onPhone() {
        return window.matchMedia("(pointer: coarse)").matches;
    }

    function dismissed() {
        try { return window.localStorage.getItem(DISMISSED) === "1"; } catch (ignored) { return false; }
    }

    function show(canInstall) {
        document.querySelectorAll("[data-install-app]").forEach(function (item) {
            item.hidden = !canInstall;
        });

        document.querySelectorAll("[data-install-banner]").forEach(function (banner) {
            banner.hidden = !canInstall || dismissed() || !onPhone();
        });
    }

    function install() {
        if (deferred) {
            deferred.prompt();
            deferred.userChoice.then(function () {
                deferred = null;
                show(false);
            });
            return;
        }

        var help = document.getElementById("install-help");

        if (help && typeof help.showModal === "function") {
            help.showModal();
        }
    }

    if ("serviceWorker" in navigator) {
        window.addEventListener("load", function () {
            navigator.serviceWorker.register("/sw.js", { scope: "/", updateViaCache: "none" }).catch(function () {
                return null;
            });
        });
    }

    window.addEventListener("beforeinstallprompt", function (event) {
        event.preventDefault();
        deferred = event;
        show(!installed());
    });

    window.addEventListener("appinstalled", function () {
        deferred = null;
        show(false);
    });

    function badge() {
        var bell = document.querySelector("[data-unread]");

        if (!bell || !("setAppBadge" in navigator)) {
            return;
        }

        var count = parseInt(bell.getAttribute("data-unread"), 10) || 0;

        (count > 0 ? navigator.setAppBadge(count) : navigator.clearAppBadge()).catch(function () {
            return null;
        });
    }

    function passkeyPrompt() {
        var banner = document.querySelector("[data-passkey-banner]");
        var KEY = "passkey-banner-dismissed";
        var gone = false;

        if (!banner) {
            return;
        }

        try { gone = window.localStorage.getItem(KEY) === "1"; } catch (ignored) { gone = false; }

        banner.hidden = gone || !onPhone() || !window.PublicKeyCredential;

        banner.querySelector("[data-passkey-dismiss]").addEventListener("click", function () {
            try { window.localStorage.setItem(KEY, "1"); } catch (ignored) { gone = true; }
            banner.hidden = true;
        });
    }

    document.addEventListener("DOMContentLoaded", function () {
        show(!installed() && onIphone());
        badge();
        passkeyPrompt();

        document.querySelectorAll("[data-install-app], [data-install-now]").forEach(function (button) {
            button.addEventListener("click", install);
        });

        document.querySelectorAll("[data-install-dismiss]").forEach(function (button) {
            button.addEventListener("click", function () {
                try { window.localStorage.setItem(DISMISSED, "1"); } catch (ignored) { deferred = deferred || null; }

                document.querySelectorAll("[data-install-banner]").forEach(function (banner) {
                    banner.hidden = true;
                });
            });
        });

        document.querySelectorAll("[data-install-close]").forEach(function (button) {
            button.addEventListener("click", function () {
                var help = document.getElementById("install-help");

                if (help) {
                    help.close();
                }
            });
        });
    });
}());
