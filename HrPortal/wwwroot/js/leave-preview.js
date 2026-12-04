(function () {
    "use strict";

    var box = document.querySelector("[data-leave-preview]");

    if (!box || !window.fetch) {
        return;
    }

    var form = box.closest("form");
    var type = form.querySelector("[name=LeaveTypeId]");
    var start = form.querySelector("[name=StartDate]");
    var end = form.querySelector("[name=EndDate]");
    var days = box.querySelector("[data-preview-days]");
    var balance = box.querySelector("[data-preview-balance]");
    var problem = box.querySelector("[data-preview-problem]");
    var away = box.querySelector("[data-preview-away]");
    var holidays = box.querySelector("[data-preview-holidays]");
    var waiting = null;
    var asked = 0;

    function number(value) {
        return (Math.round(value * 100) / 100).toString();
    }

    function plural(value, word) {
        return number(value) + " " + word + (Number(value) === 1 ? "" : "s");
    }

    function show(reply) {
        if (!reply.ready) {
            box.hidden = true;
            return;
        }

        box.hidden = false;
        box.classList.remove("is-short", "is-blocked");

        var problems = reply.problems || [];

        if (problems.length) {
            box.classList.add("is-blocked");
            days.textContent = "This request cannot be sent yet.";
            balance.textContent = "";
            problem.textContent = problems.join(" ");
            problem.hidden = false;
        } else {
            problem.hidden = true;
            days.textContent = plural(reply.days, "working day");

            if (reply.left === null || reply.left === undefined) {
                balance.textContent = "This type of leave has no balance to come off.";
            } else if (reply.after < 0) {
                box.classList.add("is-short");
                balance.textContent = "You have " + plural(reply.left, "day") + " left, so this would take you " +
                    plural(-reply.after, "day") + " below zero. HR may not approve it.";
            } else {
                balance.textContent = plural(reply.after, "day") + " left after this.";
            }
        }

        var off = reply.holidays || [];
        holidays.hidden = off.length === 0;

        if (off.length === 1) {
            holidays.querySelector("span").textContent = "You have selected " + off[0].date + " (" + off[0].name +
                "), which is a public holiday. Kindly note it will not be deducted from your leave days.";
        } else if (off.length > 1) {
            holidays.querySelector("span").textContent = "Your dates include " + off.length + " public holidays: " +
                off.map(function (h) { return h.date + " (" + h.name + ")"; }).join(", ") +
                ". Kindly note they will not be deducted from your leave days.";
        }

        var names = reply.away || [];
        away.hidden = names.length === 0;

        if (names.length) {
            away.querySelector("span").textContent = "Also away from your department then: " + names.join(", ") + ".";
        }
    }

    function ask() {
        var url = new URL(box.getAttribute("data-url"), window.location.origin);
        url.searchParams.set("leaveTypeId", type.value || "0");
        url.searchParams.set("start", start.value);
        url.searchParams.set("end", end.value);

        if (!type.value || !start.value || !end.value) {
            box.hidden = true;
            return;
        }

        var mine = ++asked;

        fetch(url, { credentials: "same-origin", headers: { "Accept": "application/json" } })
            .then(function (reply) { return reply.ok ? reply.json() : { ready: false }; })
            .then(function (reply) {
                if (mine === asked) {
                    show(reply);
                }
            })
            .catch(function () { box.hidden = true; });
    }

    function soon() {
        window.clearTimeout(waiting);
        waiting = window.setTimeout(ask, 250);
    }

    [type, start, end].forEach(function (field) {
        if (field) {
            field.addEventListener("change", soon);
            field.addEventListener("input", soon);
        }
    });

    if (start && end) {
        start.addEventListener("change", function () {
            if (start.value && (!end.value || end.value < start.value)) {
                end.value = start.value;
            }

            end.min = start.value;
        });
    }

    ask();
}());
