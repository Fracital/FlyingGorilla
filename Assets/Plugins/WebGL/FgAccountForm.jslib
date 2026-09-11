// Password managers cannot see Unity's canvas, so the login form must be real DOM.
// This overlays a native <form> on the canvas and posts results back via SendMessage.
mergeInto(LibraryManager.library, {

  FgAccountFormSupported: function () {
    return (typeof document !== "undefined") ? 1 : 0;
  },

  // mode: 0 = sign in, 1 = create/secure account
  FgAccountFormOpen: function (objectNamePtr, modeValue, usernamePtr) {
    var objectName = UTF8ToString(objectNamePtr);
    var presetUsername = UTF8ToString(usernamePtr || 0) || "";
    var mode = modeValue | 0;

    if (typeof document === "undefined") { return; }

    var send = function (method, payload) {
      try {
        if (typeof unityInstance !== "undefined" && unityInstance) {
          unityInstance.SendMessage(objectName, method, payload || "");
        } else if (typeof SendMessage === "function") {
          SendMessage(objectName, method, payload || "");
        }
      } catch (e) { /* the scene may have unloaded */ }
    };

    var existing = document.getElementById("fg-account-overlay");
    if (existing) { existing.parentNode.removeChild(existing); }

    var overlay = document.createElement("div");
    overlay.id = "fg-account-overlay";

    // A real form with a submit button is what triggers the browser's
    // save-password prompt; action/method are never actually used.
    var form = document.createElement("form");
    form.id = "fg-account-form";
    form.setAttribute("action", "#");
    form.setAttribute("method", "post");
    form.setAttribute("autocomplete", "on");

    var heading = document.createElement("h2");
    heading.textContent = mode === 1 ? "Secure your account" : "Sign in";

    var error = document.createElement("p");
    error.id = "fg-account-error";
    error.setAttribute("role", "alert");
    error.hidden = true;

    var username = document.createElement("input");
    username.type = "text";
    username.id = "fg-account-username";
    username.name = "username";
    username.placeholder = "Username";
    username.value = presetUsername;
    username.required = true;
    username.minLength = 3;
    username.maxLength = 20;
    username.autocapitalize = "none";
    username.autocorrect = "off";
    username.spellcheck = false;
    username.setAttribute("autocomplete", "username");

    var password = document.createElement("input");
    password.type = "password";
    password.id = "fg-account-password";
    password.name = "password";
    password.placeholder = "Password";
    password.required = true;
    password.maxLength = 128;
    // current-password lets managers offer a saved credential; new-password asks
    // them to generate and store one instead.
    password.setAttribute("autocomplete", mode === 1 ? "new-password" : "current-password");
    if (mode === 1) { password.minLength = 10; }

    // Which button submitted the form: 0 = log in, 1 = sign up.
    var intent = mode === 1 ? 1 : 0;

    var signUp = document.createElement("button");
    signUp.type = "submit";
    signUp.className = "fg-account-secondary";
    signUp.textContent = "Sign up";
    signUp.addEventListener("click", function () { intent = 1; });

    var logIn = document.createElement("button");
    logIn.type = "submit";
    logIn.textContent = "Log in";
    logIn.addEventListener("click", function () { intent = 0; });

    var cancel = document.createElement("button");
    cancel.type = "button";
    cancel.className = "fg-account-link";
    cancel.textContent = "Cancel";

    var actions = document.createElement("div");
    actions.className = "fg-account-actions";
    actions.appendChild(signUp);
    actions.appendChild(logIn);

    form.appendChild(heading);
    form.appendChild(error);
    form.appendChild(username);
    form.appendChild(password);
    form.appendChild(actions);
    form.appendChild(cancel);
    overlay.appendChild(form);
    document.body.appendChild(overlay);

    // Unity keeps keyboard focus on the canvas, which would swallow typing.
    var canvas = document.getElementById("unity-canvas");
    var restoreCanvasKeyboard = null;
    if (canvas) {
      try {
        var instance = (typeof unityInstance !== "undefined") ? unityInstance : null;
        if (instance && instance.Module && typeof instance.Module.SetKeyboardCaptureElement === "function") {
          instance.Module.SetKeyboardCaptureElement(null);
          restoreCanvasKeyboard = function () { instance.Module.SetKeyboardCaptureElement(canvas); };
        }
      } catch (e) { /* older loaders do not expose this */ }
    }

    var closed = false;
    var close = function () {
      if (closed) { return; }
      closed = true;
      document.removeEventListener("keydown", onKeyDown, true);
      if (restoreCanvasKeyboard) { try { restoreCanvasKeyboard(); } catch (e) {} }
      if (overlay.parentNode) { overlay.parentNode.removeChild(overlay); }
      if (canvas) { try { canvas.focus(); } catch (e) {} }
    };

    // Exposed so C# can report a server error without tearing down the form,
    // which would lose whatever the password manager just filled in.
    window.fgAccountFormFail = function (message) {
      if (closed) { return; }
      error.textContent = message || "Something went wrong";
      error.hidden = false;
      signUp.disabled = false;
      logIn.disabled = false;
      password.focus();
      password.select();
    };

    window.fgAccountFormClose = function () {
      close();
      window.fgAccountFormFail = null;
      window.fgAccountFormClose = null;
    };

    var onKeyDown = function (event) {
      if (event.key === "Escape") {
        event.stopPropagation();
        close();
        send("OnAccountFormCancelled", "");
      }
      // Keep every other keystroke away from the game's input handling.
      event.stopPropagation();
    };
    document.addEventListener("keydown", onKeyDown, true);

    cancel.addEventListener("click", function () {
      close();
      send("OnAccountFormCancelled", "");
    });

    overlay.addEventListener("mousedown", function (event) {
      if (event.target === overlay) {
        close();
        send("OnAccountFormCancelled", "");
      }
    });

    form.addEventListener("submit", function (event) {
      event.preventDefault();
      error.hidden = true;
      signUp.disabled = true;
      logIn.disabled = true;

      var payload = JSON.stringify({
        mode: mode,
        intent: intent,
        username: username.value,
        password: password.value
      });

      // Hand the credential to the password manager before the form goes away.
      if (window.PasswordCredential && navigator.credentials && navigator.credentials.store) {
        try {
          navigator.credentials.store(new window.PasswordCredential({
            id: username.value,
            password: password.value,
            name: username.value
          }));
        } catch (e) { /* Chromium-only; Safari and Firefox use the submit heuristic */ }
      }

      send("OnAccountFormSubmitted", payload);
    });

    setTimeout(function () {
      if (presetUsername) { password.focus(); } else { username.focus(); }
    }, 0);
  },

  FgAccountFormFail: function (messagePtr) {
    var message = UTF8ToString(messagePtr);
    if (typeof window !== "undefined" && typeof window.fgAccountFormFail === "function") {
      window.fgAccountFormFail(message);
    }
  },

  FgAccountFormClose: function () {
    if (typeof window !== "undefined" && typeof window.fgAccountFormClose === "function") {
      window.fgAccountFormClose();
    }
  }
});
