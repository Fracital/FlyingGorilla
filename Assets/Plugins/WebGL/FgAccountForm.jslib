// Password managers cannot see Unity's canvas, so the login form must be real DOM.
// This overlays a native <form> on the canvas and posts results back via SendMessage.
mergeInto(LibraryManager.library, {

  FgAccountFormSupported: function () {
    return (typeof document !== "undefined") ? 1 : 0;
  },

  // mode: 0 = sign in, 1 = create/secure account
  FgAccountFormOpen: function (objectNamePtr, modeValue, usernamePtr, accountJsonPtr) {
    var objectName = UTF8ToString(objectNamePtr);
    var presetUsername = UTF8ToString(usernamePtr || 0) || "";
    var accountJson = UTF8ToString(accountJsonPtr || 0) || "{}";
    var account = {};
    try { account = JSON.parse(accountJson); } catch (e) { account = {}; }
    var mode = modeValue | 0;
    var panel = "overview";
    var pendingIntent = null;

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
    form.setAttribute("role", "dialog");
    form.setAttribute("aria-modal", "true");
    form.setAttribute("aria-labelledby", "fg-account-heading");
    form.setAttribute("action", "#");
    form.setAttribute("method", "post");
    form.setAttribute("autocomplete", "on");

    var brand = document.createElement("div");
    brand.className = "fg-account-brand";

    var logo = document.createElement("img");
    logo.className = "fg-account-logo";
    logo.src = "TemplateData/icons/icon-192.png";
    logo.alt = "Flying Gorilla";

    var heading = document.createElement("h2");
    heading.id = "fg-account-heading";
    heading.textContent = mode === 1 ? "Secure your account" : "Sign in";

    var profile = document.createElement("div");
    profile.className = "fg-account-profile";
    var displayName = account.display_name || "Player";
    var identity = account.is_secured && account.username ? "@" + account.username : "Guest account";
    profile.innerHTML = "<strong></strong><span></span>";
    profile.querySelector("strong").textContent = displayName;
    profile.querySelector("span").textContent = identity;

    brand.appendChild(logo);
    brand.appendChild(heading);

    var error = document.createElement("p");
    error.id = "fg-account-error";
    error.setAttribute("role", "alert");
    error.hidden = true;

    var notice = document.createElement("p");
    notice.id = "fg-account-notice";
    notice.setAttribute("role", "status");
    notice.hidden = true;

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

    var guestPanel = document.createElement("div");
    guestPanel.className = "fg-account-panel";
    guestPanel.appendChild(username);
    guestPanel.appendChild(password);
    guestPanel.appendChild(actions);

    var securedPanel = document.createElement("div");
    securedPanel.className = "fg-account-panel";

    var displayNameInput = document.createElement("input");
    displayNameInput.type = "text";
    displayNameInput.placeholder = "Display name";
    displayNameInput.maxLength = 32;
    displayNameInput.setAttribute("autocomplete", "nickname");

    var usernameInput = document.createElement("input");
    usernameInput.type = "text";
    usernameInput.placeholder = "Username";
    usernameInput.minLength = 3;
    usernameInput.maxLength = 20;
    usernameInput.setAttribute("autocomplete", "username");

    var currentPassword = document.createElement("input");
    currentPassword.type = "password";
    currentPassword.placeholder = "Current password";
    currentPassword.maxLength = 128;
    currentPassword.setAttribute("autocomplete", "current-password");

    var newPassword = document.createElement("input");
    newPassword.type = "password";
    newPassword.placeholder = "New password";
    newPassword.minLength = 10;
    newPassword.maxLength = 128;
    newPassword.setAttribute("autocomplete", "new-password");

    var managementActions = document.createElement("div");
    managementActions.className = "fg-account-management";
    var sessionsView = document.createElement("div");
    sessionsView.className = "fg-account-sessions";
    sessionsView.hidden = true;
    var sessionsList = document.createElement("div");
    var deleteConfirm = document.createElement("div");
    deleteConfirm.className = "fg-account-confirm";
    deleteConfirm.hidden = true;

    var allButtons = [];
    var setBusy = function (busy) {
      allButtons.forEach(function (button) { button.disabled = busy; });
      form.setAttribute("aria-busy", busy ? "true" : "false");
    };
    var sendIntent = function (action, values) {
      error.hidden = true;
      notice.hidden = true;
      setBusy(true);
      pendingIntent = action;
      var payload = values || {};
      payload.intent = action;
      payload.mode = mode;
      send("OnAccountFormSubmitted", JSON.stringify(payload));
    };
    var actionButton = function (label, className, action) {
      var button = document.createElement("button");
      button.type = "button";
      button.textContent = label;
      if (className) { button.className = className; }
      button.addEventListener("click", action);
      allButtons.push(button);
      return button;
    };

    var deviceType = function (userAgent) {
      var ua = (userAgent || "").toLowerCase();
      if (ua.indexOf("iphone") >= 0) { return "iPhone"; }
      if (ua.indexOf("ipad") >= 0) { return "iPad"; }
      if (ua.indexOf("android") >= 0) { return "Android"; }
      if (ua.indexOf("windows") >= 0) { return "Windows PC"; }
      if (ua.indexOf("macintosh") >= 0 || ua.indexOf("mac os") >= 0) { return "Mac"; }
      if (ua.indexOf("linux") >= 0) { return "Linux PC"; }
      if (ua.indexOf("unityplayer") >= 0) { return "Game client"; }
      return "Browser";
    };
    var lastSeen = function (value) {
      if (!value) { return "Unknown"; }
      var seen = new Date(value);
      return isNaN(seen.getTime()) ? value : seen.toLocaleString([], {
        year: "numeric", month: "short", day: "numeric", hour: "numeric", minute: "2-digit"
      });
    };

    var openPanel = function (nextPanel, focusTarget) {
      panel = nextPanel;
      error.hidden = true;
      notice.hidden = true;
      render(account, null, "");
      if (focusTarget) { setTimeout(function () { focusTarget.focus(); }, 0); }
    };
    var rename = actionButton("Edit display name", "", function () {
      displayNameInput.value = account.display_name || "";
      openPanel("rename", displayNameInput);
    });
    var renameUsername = actionButton("Edit username", "", function () {
      usernameInput.value = account.username || "";
      openPanel("username", usernameInput);
    });
    var changePassword = actionButton("Password", "", function () {
      currentPassword.value = "";
      newPassword.value = "";
      openPanel("password", currentPassword);
    });
    var sessions = actionButton("Sessions", "fg-account-secondary", function () {
      panel = "sessions";
      sendIntent(4);
    });
    var signOut = actionButton("Sign out", "fg-account-secondary", function () {
      sendIntent(5);
    });
    var signOutAll = actionButton("Sign out all devices", "fg-account-secondary", function () {
      sendIntent(6);
    });
    var showDelete = actionButton("Delete account", "fg-account-danger", function () {
      openPanel("delete");
    });
    var confirmDelete = actionButton("Delete permanently", "fg-account-danger", function () {
      sendIntent(7);
    });
    var cancelDelete = actionButton("Keep account", "fg-account-secondary", function () {
      openPanel("overview");
    });

    var securedActions = document.createElement("div");
    securedActions.className = "fg-account-actions fg-account-secured-actions";
    var securedPrimary = actionButton("Save", "", function () {
      if (panel === "rename") {
        sendIntent(2, { display_name: displayNameInput.value });
      } else if (panel === "username") {
        sendIntent(9, { new_username: usernameInput.value });
      } else if (panel === "password") {
        sendIntent(3, { current_password: currentPassword.value, new_password: newPassword.value });
      } else if (panel === "sessions") {
        sendIntent(4);
      }
    });
    var securedBack = actionButton("Back", "fg-account-secondary", function () {
      openPanel("overview");
    });
    securedActions.appendChild(securedPrimary);
    securedActions.appendChild(securedBack);

    var deleteWarning = document.createElement("p");
    deleteWarning.textContent = "Delete this account and all server progress?";
    deleteConfirm.appendChild(deleteWarning);
    deleteConfirm.appendChild(confirmDelete);
    deleteConfirm.appendChild(cancelDelete);
    managementActions.appendChild(rename);
    managementActions.appendChild(renameUsername);
    managementActions.appendChild(changePassword);
    managementActions.appendChild(sessions);
    managementActions.appendChild(signOut);
    managementActions.appendChild(showDelete);
    securedPanel.appendChild(displayNameInput);
    securedPanel.appendChild(usernameInput);
    securedPanel.appendChild(currentPassword);
    securedPanel.appendChild(newPassword);
    securedPanel.appendChild(managementActions);
    sessionsView.appendChild(signOutAll);
    sessionsView.appendChild(sessionsList);
    securedPanel.appendChild(sessionsView);
    securedPanel.appendChild(deleteConfirm);
    securedPanel.appendChild(securedActions);

    allButtons.push(signUp, logIn);

    form.appendChild(brand);
    form.appendChild(profile);
    form.appendChild(error);
    form.appendChild(notice);
    form.appendChild(guestPanel);
    form.appendChild(securedPanel);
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
      overlay.classList.add("fg-account-closing");
      var reduceMotion = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
      setTimeout(function () {
        if (overlay.parentNode) { overlay.parentNode.removeChild(overlay); }
        if (canvas) { try { canvas.focus(); } catch (e) {} }
      }, reduceMotion ? 0 : 300);
    };

    var render = function (nextAccount, sessionList, message) {
      account = nextAccount || {};
      var secured = !!account.is_secured;
      if (!secured) { panel = "overview"; }
      if (secured && (pendingIntent === 2 || pendingIntent === 3 || pendingIntent === 9)) { panel = "overview"; }
      pendingIntent = null;
      heading.textContent = !secured ? "Save your progress" :
        panel === "rename" ? "Edit display name" :
        panel === "username" ? "Edit username" :
        panel === "password" ? "Change password" :
        panel === "sessions" ? "Sessions" :
        panel === "delete" ? "Delete account" : "Account";
      profile.querySelector("strong").textContent = account.display_name || "Player";
      profile.querySelector("span").textContent = secured && account.username ? "@" + account.username : "Guest account";
      profile.hidden = secured && panel !== "overview";
      guestPanel.hidden = secured;
      securedPanel.hidden = !secured;
      displayNameInput.hidden = !secured || panel !== "rename";
      usernameInput.hidden = !secured || panel !== "username";
      currentPassword.hidden = !secured || panel !== "password";
      newPassword.hidden = !secured || panel !== "password";
      managementActions.hidden = !secured || panel !== "overview";
      sessionsView.hidden = !secured || panel !== "sessions";
      deleteConfirm.hidden = !secured || panel !== "delete";
      securedActions.hidden = !secured || panel === "overview" || panel === "delete";
      cancel.hidden = secured && panel !== "overview";
      cancel.textContent = secured ? "Close" : "Cancel";
      securedPrimary.textContent = panel === "rename" ? "Save name" :
        panel === "username" ? "Save username" :
        panel === "password" ? "Change password" : "Refresh";
      if (sessionList && sessionList.sessions) {
        sessionsList.textContent = "";
        sessionList.sessions.forEach(function (session) {
          var row = document.createElement("div");
          row.className = "fg-account-session";
          var details = document.createElement("div");
          var device = document.createElement("strong");
          device.textContent = deviceType(session.user_agent);
          var seen = document.createElement("span");
          seen.textContent = "Last seen " + lastSeen(session.last_seen_at || session.issued_at);
          details.appendChild(device);
          details.appendChild(seen);
          var logout = actionButton("Log out", "fg-account-session-logout", function () {
            sendIntent(8, { session_id: session.id, session_current: !!session.current });
          });
          row.appendChild(details);
          row.appendChild(logout);
          sessionsList.appendChild(row);
        });
      }
      if (message) {
        notice.textContent = message;
        notice.hidden = false;
      }
      error.hidden = true;
      setBusy(false);
    };

    // Exposed so C# can report a server error without tearing down the form.
    window.fgAccountFormFail = function (message) {
      if (closed) { return; }
      error.textContent = message || "Something went wrong";
      error.hidden = false;
      setBusy(false);
      var target = !account.is_secured ? password : panel === "username" ? usernameInput :
        panel === "password" ? currentPassword : displayNameInput;
      if (!target.hidden) { target.focus(); }
    };

    window.fgAccountFormUpdate = function (nextAccountJson, sessionsJson, message) {
      if (closed) { return; }
      var nextAccount = {};
      var sessionList = null;
      try { nextAccount = JSON.parse(nextAccountJson || "{}"); } catch (e) {}
      try { sessionList = sessionsJson ? JSON.parse(sessionsJson) : null; } catch (e) {}
      render(nextAccount, sessionList, message || "");
    };

    window.fgAccountFormClose = function () {
      close();
      window.fgAccountFormFail = null;
      window.fgAccountFormUpdate = null;
      window.fgAccountFormClose = null;
    };

    var onKeyDown = function (event) {
      if (event.key === "Escape") {
        event.preventDefault();
        event.stopPropagation();
        close();
        send("OnAccountFormCancelled", "");
      }
      if (event.key === "Tab") {
        var focusable = Array.prototype.filter.call(form.querySelectorAll("button:not([disabled]), input:not([disabled])"), function (element) {
          return !element.hidden && !element.closest("[hidden]");
        });
        if (focusable.length) {
          var first = focusable[0];
          var last = focusable[focusable.length - 1];
          if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
          else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
        }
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
      if (account.is_secured) { return; }
      error.hidden = true;
      setBusy(true);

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

    render(account, null, "");

    setTimeout(function () {
      if (account.is_secured) { cancel.focus(); }
      else if (presetUsername) { password.focus(); }
      else { username.focus(); }
    }, 0);
  },

  FgAccountFormFail: function (messagePtr) {
    var message = UTF8ToString(messagePtr);
    if (typeof window !== "undefined" && typeof window.fgAccountFormFail === "function") {
      window.fgAccountFormFail(message);
    }
  },

  FgAccountFormUpdate: function (accountJsonPtr, sessionsJsonPtr, messagePtr) {
    var accountJson = UTF8ToString(accountJsonPtr || 0);
    var sessionsJson = UTF8ToString(sessionsJsonPtr || 0);
    var message = UTF8ToString(messagePtr || 0);
    if (typeof window !== "undefined" && typeof window.fgAccountFormUpdate === "function") {
      window.fgAccountFormUpdate(accountJson, sessionsJson, message);
    }
  },

  FgAccountFormClose: function () {
    if (typeof window !== "undefined" && typeof window.fgAccountFormClose === "function") {
      window.fgAccountFormClose();
    }
  }
});
