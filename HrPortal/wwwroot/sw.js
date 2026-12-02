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
