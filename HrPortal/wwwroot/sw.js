(function () {
    "use strict";

    var CACHE = "offline-v1";
    var OFFLINE = "/offline";

    self.addEventListener("install", function (event) {
        event.waitUntil(
            caches.open(CACHE)
                .then(function (cache) { return cache.add(new Request(OFFLINE, { cache: "reload" })); })
                .then(function () { return self.skipWaiting(); }));
    });

    self.addEventListener("activate", function (event) {
        event.waitUntil(
            caches.keys()
                .then(function (names) {
                    return Promise.all(names
                        .filter(function (name) { return name !== CACHE; })
                        .map(function (name) { return caches.delete(name); }));
                })
                .then(function () { return self.clients.claim(); }));
    });

    self.addEventListener("push", function (event) {
        var data = {};

        try { data = event.data ? event.data.json() : {}; } catch (ignored) { data = {}; }

        var shown = self.registration.showNotification(data.title || "New notification", {
            body: data.body || "",
            icon: "/app-icon.png",
            data: { url: data.url || "/MyNotifications" }
        });

        var counted = self.navigator && "setAppBadge" in self.navigator && typeof data.count === "number"
            ? (data.count > 0 ? self.navigator.setAppBadge(data.count) : self.navigator.clearAppBadge()).catch(function () { return null; })
            : Promise.resolve();

        event.waitUntil(Promise.all([shown, counted]));
    });

    self.addEventListener("notificationclick", function (event) {
        event.notification.close();

        var target = new URL((event.notification.data && event.notification.data.url) || "/", self.location.origin);

        if (target.origin !== self.location.origin) {
            target = new URL("/MyNotifications", self.location.origin);
        }

        event.waitUntil(
            self.clients.matchAll({ type: "window", includeUncontrolled: true }).then(function (windows) {
                for (var i = 0; i < windows.length; i++) {
                    if ("navigate" in windows[i]) {
                        return windows[i].focus().then(function (w) { return w.navigate(target.href); });
                    }
                }

                return self.clients.openWindow(target.href);
            }));
    });

    self.addEventListener("fetch", function (event) {
        if (event.request.mode !== "navigate") {
            return;
        }

        event.respondWith(
            fetch(event.request).catch(function () {
                return caches.match(OFFLINE).then(function (page) {
                    return page || new Response("You are offline.", { headers: { "Content-Type": "text/plain" } });
                });
            }));
    });
}());
