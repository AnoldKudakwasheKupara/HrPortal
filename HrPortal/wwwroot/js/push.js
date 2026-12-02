(function () {
    "use strict";

    var DISMISSED = "push-banner-dismissed";

    var boxes = Array.prototype.slice.call(document.querySelectorAll("[data-push]"));

    if (!boxes.length) {
        return;
    }

    var ua = navigator.userAgent;
    var apple = /iPhone|iPad|iPod/.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1);
    var installed = window.matchMedia("(display-mode: standalone)").matches || navigator.standalone === true;
    var supported = "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;

    function toBytes(text) {
        var base64 = text.replace(/-/g, "+").replace(/_/g, "/");
        var binary = window.atob(base64 + "===".slice((base64.length + 3) % 4));
        var bytes = new Uint8Array(binary.length);

        for (var i = 0; i < binary.length; i++) {
            bytes[i] = binary.charCodeAt(i);
        }

        return bytes;
    }

    function dismissed() {
        try { return window.localStorage.getItem(DISMISSED) === "1"; } catch (ignored) { return false; }
    }

    function post(box, url, subscription) {
        var token = box.querySelector("input[name=__RequestVerificationToken]");

        return fetch(url, {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json", "RequestVerificationToken": token ? token.value : "" },
            body: JSON.stringify(subscription)
        }).then(function (reply) {
            if (!reply.ok) {
                throw new Error("The portal did not accept this device.");
            }
        });
    }

    function current() {
        return navigator.serviceWorker.ready.then(function (registration) {
            return registration.pushManager.getSubscription().then(function (subscription) {
                return { registration: registration, subscription: subscription };
            });
        });
    }

    function show(box, state, note) {
        var on = box.querySelector("[data-push-on]");
        var off = box.querySelector("[data-push-off]");
        var status = box.querySelector("[data-push-status]");
        var banner = box.getAttribute("data-banner") === "true";

        if (banner) {
            box.hidden = state !== "off" || dismissed() || !window.matchMedia("(pointer: coarse)").matches;
            return;
        }

        box.hidden = false;

        if (on) { on.hidden = state !== "off"; }
        if (off) { off.hidden = state !== "on"; }

        if (status) {
            status.textContent = note || {
                on: "On. You will be told here as soon as something happens.",
                off: "Off. Turn on to be told here when leave is approved or something needs you.",
                denied: "Blocked in this browser's settings. Allow notifications for this site there, then come back.",
                install: "On an iPhone, install the app to your Home Screen first, then turn notifications on from the app.",
                unsupported: "This browser cannot show notifications. Try Chrome, Safari or Edge, kept up to date."
            }[state];
        }
    }

    function showAll(state, note) {
        boxes.forEach(function (box) { show(box, state, note); });
    }

    function refresh() {
        if (!supported) {
            showAll(apple && !installed ? "install" : "unsupported");
            return;
        }

        if (Notification.permission === "denied") {
            showAll("denied");
            return;
        }

        current().then(function (now) {
            if (now.subscription && Notification.permission === "granted") {
                showAll("on");
                post(boxes[0], boxes[0].getAttribute("data-subscribe-url"), now.subscription).catch(function () { return null; });
            } else {
                showAll("off");
            }
        }).catch(function () { showAll("unsupported"); });
    }

    function turnOn(box) {
        Notification.requestPermission().then(function (permission) {
            if (permission !== "granted") {
                showAll(permission === "denied" ? "denied" : "off");
                return null;
            }

            return fetch(box.getAttribute("data-key-url"), { credentials: "same-origin" })
                .then(function (reply) { return reply.text(); })
                .then(function (key) {
                    return current().then(function (now) {
                        return now.subscription || now.registration.pushManager.subscribe({
                            userVisibleOnly: true,
                            applicationServerKey: toBytes(key.trim())
                        });
                    });
                })
                .then(function (subscription) {
                    return post(box, box.getAttribute("data-subscribe-url"), subscription);
                })
                .then(function () { showAll("on"); });
        }).catch(function () {
            showAll("off", "That did not work. Check your connection and try again.");
        });
    }

    function turnOff(box) {
        current().then(function (now) {
            if (!now.subscription) {
                return null;
            }

            return post(box, box.getAttribute("data-unsubscribe-url"), now.subscription)
                .catch(function () { return null; })
                .then(function () { return now.subscription.unsubscribe(); });
        }).then(function () { showAll("off"); });
    }

    boxes.forEach(function (box) {
        var on = box.querySelector("[data-push-on]");
        var off = box.querySelector("[data-push-off]");
        var dismiss = box.querySelector("[data-push-dismiss]");

        if (on) { on.addEventListener("click", function () { turnOn(box); }); }
        if (off) { off.addEventListener("click", function () { turnOff(box); }); }

        if (dismiss) {
            dismiss.addEventListener("click", function () {
                try { window.localStorage.setItem(DISMISSED, "1"); } catch (ignored) { box.hidden = true; }
                box.hidden = true;
            });
        }
    });

    refresh();
}());
