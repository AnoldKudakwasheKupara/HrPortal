(function () {
    "use strict";

    var supported = !!(window.PublicKeyCredential && navigator.credentials && window.fetch);

    function toBytes(text) {
        var base64 = text.replace(/-/g, "+").replace(/_/g, "/");
        var padded = base64 + "===".slice((base64.length + 3) % 4);
        var binary = window.atob(padded);
        var bytes = new Uint8Array(binary.length);

        for (var i = 0; i < binary.length; i++) {
            bytes[i] = binary.charCodeAt(i);
        }

        return bytes.buffer;
    }

    function toText(buffer) {
        var bytes = new Uint8Array(buffer);
        var binary = "";

        for (var i = 0; i < bytes.length; i++) {
            binary += String.fromCharCode(bytes[i]);
        }

        return window.btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
    }

    function creationOptions(json) {
        if (PublicKeyCredential.parseCreationOptionsFromJSON) {
            return PublicKeyCredential.parseCreationOptionsFromJSON(json);
        }

        json.challenge = toBytes(json.challenge);
        json.user.id = toBytes(json.user.id);
        (json.excludeCredentials || []).forEach(function (c) { c.id = toBytes(c.id); });

        return json;
    }

    function requestOptions(json) {
        if (PublicKeyCredential.parseRequestOptionsFromJSON) {
            return PublicKeyCredential.parseRequestOptionsFromJSON(json);
        }

        json.challenge = toBytes(json.challenge);
        (json.allowCredentials || []).forEach(function (c) { c.id = toBytes(c.id); });

        return json;
    }

    function serialise(credential) {
        if (typeof credential.toJSON === "function") {
            return JSON.stringify(credential.toJSON());
        }

        var r = credential.response;
        var response = { clientDataJSON: toText(r.clientDataJSON) };

        if (r.attestationObject) {
            response.attestationObject = toText(r.attestationObject);
            response.transports = typeof r.getTransports === "function" ? r.getTransports() : [];
        } else {
            response.authenticatorData = toText(r.authenticatorData);
            response.signature = toText(r.signature);
            response.userHandle = r.userHandle ? toText(r.userHandle) : null;
        }

        return JSON.stringify({
            id: credential.id,
            rawId: toText(credential.rawId),
            type: credential.type,
            authenticatorAttachment: credential.authenticatorAttachment || null,
            clientExtensionResults: credential.getClientExtensionResults(),
            response: response
        });
    }

    function options(form, url) {
        var token = form.querySelector("input[name=__RequestVerificationToken]");

        return fetch(url, {
            method: "POST",
            credentials: "same-origin",
            headers: { "RequestVerificationToken": token ? token.value : "" }
        }).then(function (reply) {
            if (!reply.ok) {
                throw new Error("options");
            }

            return reply.json();
        }).then(function (json) {
            return json.publicKey || json;
        });
    }

    function failed(form, error, text) {
        var box = form.querySelector("[data-passkey-error]");

        if (!error || error.name === "NotAllowedError" || error.name === "AbortError") {
            text = "Cancelled. Try again when you are ready.";
        }

        if (box) {
            box.textContent = text;
            box.hidden = false;
        }
    }

    var signIn = document.getElementById("passkey-sign-in");

    if (signIn && supported) {
        signIn.hidden = false;

        signIn.querySelector("[data-passkey-sign-in]").addEventListener("click", function () {
            var button = this;
            button.disabled = true;

            options(signIn, button.getAttribute("data-options-url"))
                .then(function (json) {
                    return navigator.credentials.get({ publicKey: requestOptions(json) });
                })
                .then(function (credential) {
                    signIn.querySelector("input[name=credential]").value = serialise(credential);
                    signIn.submit();
                })
                .catch(function (error) {
                    button.disabled = false;
                    failed(signIn, error, "That did not work. Sign in with your password instead.");
                });
        });
    }

    var add = document.querySelector("[data-passkey-add]");

    if (add && !supported) {
        add.hidden = true;
        document.querySelectorAll("[data-passkey-unsupported]").forEach(function (note) { note.hidden = false; });
    }

    if (add && supported) {
        var name = add.querySelector("input[name=name]");

        if (name && !name.value) {
            var ua = navigator.userAgent;
            name.value = /iPhone/.test(ua) ? "iPhone" : /iPad/.test(ua) ? "iPad" : /Android/.test(ua) ? "Android phone"
                : /Mac/.test(ua) ? "Mac" : /Windows/.test(ua) ? "Windows computer" : "";
        }

        add.querySelector("[data-passkey-create]").addEventListener("click", function () {
            var button = this;
            button.disabled = true;

            options(add, add.getAttribute("data-options-url"))
                .then(function (json) {
                    return navigator.credentials.create({ publicKey: creationOptions(json) });
                })
                .then(function (credential) {
                    add.querySelector("input[name=credential]").value = serialise(credential);
                    add.submit();
                })
                .catch(function (error) {
                    button.disabled = false;
                    failed(add, error, error && error.name === "InvalidStateError"
                        ? "This device is already set up."
                        : "That did not work. Check the device has a screen lock, then try again.");
                });
        });
    }
}());
