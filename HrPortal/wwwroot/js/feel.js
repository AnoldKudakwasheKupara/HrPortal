(function () {
    "use strict";

    var phone = window.matchMedia("(max-width: 767.98px)");
    var installed = window.matchMedia("(display-mode: standalone)").matches || navigator.standalone === true;
    var calm = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    function foldOnPhones() {
        if (!phone.matches) {
            return;
        }

        document.querySelectorAll(".phone-fold").forEach(function (card) {
            var head = card.querySelector(".card-header");

            if (!head || card.querySelector(".is-invalid, .field-validation-error")) {
                return;
            }

            card.classList.add("is-folded");
            head.setAttribute("role", "button");
            head.setAttribute("tabindex", "0");
            head.setAttribute("aria-expanded", "false");

            function toggle() {
                var open = card.classList.toggle("is-folded") === false;
                head.setAttribute("aria-expanded", open ? "true" : "false");
            }

            head.addEventListener("click", toggle);
            head.addEventListener("keydown", function (event) {
                if (event.key === "Enter" || event.key === " ") {
                    event.preventDefault();
                    toggle();
                }
            });
        });
    }

    function stickyActions() {
        if (!phone.matches) {
            return;
        }

        document.querySelectorAll("main form").forEach(function (form) {
            var last = form.lastElementChild;

            while (last && (last.tagName === "INPUT" || last.tagName === "SCRIPT")) {
                last = last.previousElementSibling;
            }

            if (!last || form.closest("dialog, .table-responsive, .install-banner, [hidden]") || form.offsetParent === null) {
                return;
            }

            if (last.tagName === "BUTTON" || (last.tagName === "A" && last.classList.contains("btn"))) {
                var trailing = [];
                var at = last;

                while (at && (at.tagName === "BUTTON" || (at.tagName === "A" && at.classList.contains("btn")))) {
                    trailing.unshift(at);
                    at = at.previousElementSibling;
                }

                var row = document.createElement("div");
                last.parentNode.insertBefore(row, last.nextSibling);
                trailing.forEach(function (element) { row.appendChild(element); });
                last = row;
            }

            var main = last.querySelector("button[type=submit].btn-primary, button[type=submit].btn-gold");
            var fields = form.querySelectorAll("input:not([type=hidden]):not([type=checkbox]), select, textarea").length;

            if (main && last.querySelectorAll("button, a.btn").length <= 3 && fields >= 2 && !document.querySelector(".sticky-actions")) {
                if (!form.id) {
                    form.id = "page-form-" + Math.random().toString(36).slice(2, 8);
                }

                last.querySelectorAll("button").forEach(function (button) {
                    button.setAttribute("form", form.id);
                });

                last.classList.add("sticky-actions");
                document.body.appendChild(last);
                document.body.classList.add("has-sticky-actions");
            }
        });
    }

    function pullToRefresh() {
        if (!installed || !("ontouchstart" in window)) {
            return;
        }

        var scroller = document.querySelector(".content") || document.scrollingElement;
        var hint = document.createElement("div");
        var startY = null;
        var pulled = 0;
        var READY = 70;

        hint.className = "pull-hint";
        hint.setAttribute("aria-hidden", "true");
        hint.innerHTML = "<i class=\"fas fa-arrow-down\"></i>";
        document.body.appendChild(hint);

        function atTop() {
            return (scroller.scrollTop || 0) <= 0 && window.scrollY <= 0;
        }

        scroller.addEventListener("touchstart", function (event) {
            startY = atTop() && event.touches.length === 1 && !document.querySelector("dialog[open]")
                ? event.touches[0].clientY
                : null;
            pulled = 0;
        }, { passive: true });

        scroller.addEventListener("touchmove", function (event) {
            if (startY === null) {
                return;
            }

            pulled = Math.max(0, event.touches[0].clientY - startY);

            if (pulled > 0 && atTop()) {
                var shown = Math.min(pulled, READY * 1.4);
                hint.style.transform = "translate(-50%, " + (shown - 40) + "px)";
                hint.style.opacity = Math.min(1, pulled / READY);
                hint.classList.toggle("is-ready", pulled >= READY);
            }
        }, { passive: true });

        scroller.addEventListener("touchend", function () {
            if (startY !== null && pulled >= READY && atTop()) {
                hint.classList.add("is-loading");
                window.location.reload();
                return;
            }

            startY = null;
            hint.style.transform = "";
            hint.style.opacity = "";
            hint.classList.remove("is-ready");
        }, { passive: true });
    }

    function pressFeedback() {
        if (calm) {
            return;
        }

        document.addEventListener("pointerdown", function (event) {
            var target = event.target.closest(".btn, .nav-item, .bottom-nav-item, .kpi, .bento-card, .dash-btn, .account-sheet-item, .table-stack tbody tr, a.doc-row");

            if (!target) {
                return;
            }

            target.classList.add("is-pressed");

            function release() {
                target.classList.remove("is-pressed");
                window.removeEventListener("pointerup", release);
                window.removeEventListener("pointercancel", release);
            }

            window.addEventListener("pointerup", release);
            window.addEventListener("pointercancel", release);
        }, { passive: true });
    }

    document.addEventListener("DOMContentLoaded", function () {
        foldOnPhones();
        pullToRefresh();
        pressFeedback();
    });

    window.addEventListener("load", stickyActions);
}());
