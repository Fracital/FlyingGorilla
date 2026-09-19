// Password managers cannot see Unity's canvas, so the login form must be real DOM.
// This overlays a native <form> on the canvas and posts results back via SendMessage.
mergeInto(LibraryManager.library, {

  FgAccountFormSupported: function () {
    return (typeof document !== "undefined") ? 1 : 0;
  },

  FgPasskeySupported: function () {
    return (typeof window !== "undefined" && window.isSecureContext &&
      typeof window.PublicKeyCredential === "function" &&
      typeof navigator !== "undefined" && navigator.credentials &&
      typeof navigator.credentials.get === "function" &&
      typeof navigator.credentials.create === "function") ? 1 : 0;
  },

  // mode: 0 = sign in, 1 = create/secure account
  FgAccountFormOpen: function (objectNamePtr, modeValue, usernamePtr, accountJsonPtr) {
    var objectName = UTF8ToString(objectNamePtr);
    var presetUsername = UTF8ToString(usernamePtr || 0) || "";
    var accountJson = UTF8ToString(accountJsonPtr || 0) || "{}";
    var account = {};
    try { account = JSON.parse(accountJson); } catch (e) { account = {}; }
    var mode = modeValue | 0;
    var passkeysSupported = !!(window.isSecureContext &&
      typeof window.PublicKeyCredential === "function" && navigator.credentials &&
      typeof navigator.credentials.get === "function" && typeof navigator.credentials.create === "function");
    var panel = "overview";
    var pendingIntent = null;
    var pendingPasskeyRequest = null;
    var editingPasskeyId = null;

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
    var phoneUserAgent = /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent || "");
    var touchDevice = navigator.maxTouchPoints > 0 ||
      (window.matchMedia && window.matchMedia("(pointer: coarse)").matches);
    var phoneLayout = phoneUserAgent || touchDevice;
    if (phoneLayout) { overlay.classList.add("fg-account-phone"); }

    // FG_ACCOUNT_LAYOUT_BEGIN
    var updateAccountViewport = function () {
      var viewport = window.visualViewport;
      var viewportWidth = Math.round(viewport ? viewport.width : window.innerWidth);
      var viewportHeight = Math.round(viewport ? viewport.height : window.innerHeight);
      // Use one coordinate system throughout. screen.width is not interchangeable
      // with CSS viewport pixels when Android browsers expose a desktop layout viewport.
      var uiScale = phoneLayout ? Math.max(1, Math.min(1.8, viewportWidth / 430)) : 1;
      overlay.style.setProperty("--fg-account-viewport-width", viewportWidth + "px");
      overlay.style.setProperty("--fg-account-viewport-height", viewportHeight + "px");
      overlay.style.setProperty("--fg-account-scale", uiScale.toFixed(3));
    };
    updateAccountViewport();
    // FG_ACCOUNT_LAYOUT_END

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
    // This mixed sign-up/sign-in form must advertise an existing credential on
    // first render so desktop password managers fill both fields.
    password.setAttribute("autocomplete", "current-password");
    if (mode === 1) { password.minLength = 10; }

    // Which button submitted the form: 0 = log in, 1 = sign up.
    var intent = mode === 1 ? 1 : 0;

    var signUp = document.createElement("button");
    signUp.type = "submit";
    signUp.className = "fg-account-secondary fg-account-sign-up";
    signUp.textContent = "Sign up";
    signUp.addEventListener("click", function () {
      intent = 1;
      password.minLength = 10;
      password.setAttribute("autocomplete", "new-password");
    });

    var logIn = document.createElement("button");
    logIn.type = "submit";
    logIn.textContent = "Log in";
    logIn.addEventListener("click", function () {
      intent = 0;
      password.removeAttribute("minlength");
      password.setAttribute("autocomplete", "current-password");
    });

    var cancel = document.createElement("button");
    cancel.type = "button";
    cancel.className = "fg-account-link";
    cancel.textContent = "Cancel";

    var actions = document.createElement("div");
    actions.className = "fg-account-actions";
    actions.appendChild(signUp);
    actions.appendChild(logIn);
    var passkeyLogin = document.createElement("button");
    passkeyLogin.type = "button";
    passkeyLogin.className = "fg-account-secondary fg-account-passkey-login";
    passkeyLogin.textContent = "Sign in with passkey";
    passkeyLogin.hidden = !passkeysSupported;
    passkeyLogin.addEventListener("click", function () { sendIntent(14); });
    actions.appendChild(passkeyLogin);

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

    var passkeyNameInput = document.createElement("input");
    passkeyNameInput.type = "text";
    passkeyNameInput.placeholder = "Passkey name";
    passkeyNameInput.minLength = 1;
    passkeyNameInput.maxLength = 32;
    passkeyNameInput.setAttribute("autocomplete", "off");

    var managementActions = document.createElement("div");
    managementActions.className = "fg-account-management";
    var sessionsView = document.createElement("div");
    sessionsView.className = "fg-account-sessions";
    sessionsView.hidden = true;
    var sessionsList = document.createElement("div");
    var passkeysView = document.createElement("div");
    passkeysView.className = "fg-account-passkeys";
    passkeysView.hidden = true;
    var passkeysList = document.createElement("div");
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
      render(account, null, null, "");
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
    var managePasskeys = actionButton("Manage passkeys", "", function () {
      panel = "passkeys";
      sendIntent(11);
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
    var showDelete = actionButton("Delete account", "fg-account-danger fg-account-delete-account", function () {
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
      } else if (panel === "passkey-name") {
        var passkeyName = passkeyNameInput.value.trim();
        if (!passkeyName || passkeyName.length > 32) {
          error.textContent = "Passkey name must be 1 to 32 characters";
          error.hidden = false;
          passkeyNameInput.focus();
        } else if (pendingPasskeyRequest) {
          pendingPasskeyRequest.name = passkeyName;
          var request = pendingPasskeyRequest;
          pendingPasskeyRequest = null;
          delete request.suggested_name;
          panel = "passkeys";
          setBusy(true);
          send("OnPasskeyCompleted", JSON.stringify(request));
        } else if (editingPasskeyId) {
          sendIntent(12, { credential_id: editingPasskeyId, passkey_name: passkeyName });
          editingPasskeyId = null;
        }
      } else if (panel === "sessions") {
        sendIntent(4);
      } else if (panel === "passkeys") {
        sendIntent(11);
      }
    });
    var securedBack = actionButton("Back", "fg-account-secondary", function () {
      if (panel === "passkey-name" && pendingPasskeyRequest) {
        pendingPasskeyRequest = null;
        send("OnPasskeyCancelled", "");
      }
      editingPasskeyId = null;
      if (panel === "passkey-name") {
        openPanel("passkeys");
        return;
      }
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
    managementActions.appendChild(managePasskeys);
    managePasskeys.hidden = !passkeysSupported;
    managementActions.appendChild(sessions);
    managementActions.appendChild(signOut);
    managementActions.appendChild(showDelete);
    securedPanel.appendChild(displayNameInput);
    securedPanel.appendChild(usernameInput);
    securedPanel.appendChild(currentPassword);
    securedPanel.appendChild(newPassword);
    securedPanel.appendChild(passkeyNameInput);
    securedPanel.appendChild(managementActions);
    sessionsView.appendChild(signOutAll);
    sessionsView.appendChild(sessionsList);
    securedPanel.appendChild(sessionsView);
    var addPasskey = actionButton("Add new", "", function () { sendIntent(10); });
    addPasskey.hidden = !passkeysSupported;
    passkeysView.appendChild(addPasskey);
    passkeysView.appendChild(passkeysList);
    securedPanel.appendChild(passkeysView);
    securedPanel.appendChild(deleteConfirm);
    securedPanel.appendChild(securedActions);

    allButtons.push(signUp, logIn, passkeyLogin);

    form.appendChild(brand);
    form.appendChild(profile);
    form.appendChild(error);
    form.appendChild(guestPanel);
    form.appendChild(securedPanel);
    form.appendChild(cancel);
    overlay.appendChild(form);
    document.body.appendChild(overlay);

    // One bounded diagnostic per open. This is intentionally enough to diagnose
    // real-device viewport scaling without logging credentials or account data.
    requestAnimationFrame(function () {
      var bounds = form.getBoundingClientRect();
      var viewport = window.visualViewport;
      console.info("[FGDEBUG account-layout]", JSON.stringify({
        phone: phoneLayout,
        inner: [window.innerWidth, window.innerHeight],
        visual: viewport ? [viewport.width, viewport.height, viewport.scale] : null,
        screen: window.screen ? [window.screen.width, window.screen.height] : null,
        dpr: window.devicePixelRatio || 1,
        form: [Math.round(bounds.left), Math.round(bounds.top), Math.round(bounds.width), Math.round(bounds.height)]
      }));
    });

    window.addEventListener("resize", updateAccountViewport, { passive: true });
    window.addEventListener("orientationchange", updateAccountViewport, { passive: true });
    if (window.visualViewport) {
      window.visualViewport.addEventListener("resize", updateAccountViewport, { passive: true });
      window.visualViewport.addEventListener("scroll", updateAccountViewport, { passive: true });
    }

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
    var cancelPendingPasskey = function () {
      if (!pendingPasskeyRequest) { return; }
      pendingPasskeyRequest = null;
      send("OnPasskeyCancelled", "");
    };
    var close = function () {
      if (closed) { return; }
      cancelPendingPasskey();
      closed = true;
      document.removeEventListener("keydown", onKeyDown, true);
      window.removeEventListener("resize", updateAccountViewport);
      window.removeEventListener("orientationchange", updateAccountViewport);
      if (window.visualViewport) {
        window.visualViewport.removeEventListener("resize", updateAccountViewport);
        window.visualViewport.removeEventListener("scroll", updateAccountViewport);
      }
      if (restoreCanvasKeyboard) { try { restoreCanvasKeyboard(); } catch (e) {} }
      overlay.classList.add("fg-account-closing");
      var reduceMotion = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
      setTimeout(function () {
        if (overlay.parentNode) { overlay.parentNode.removeChild(overlay); }
        if (canvas) { try { canvas.focus(); } catch (e) {} }
      }, reduceMotion ? 0 : 300);
    };

    var render = function (nextAccount, sessionList, passkeyList, message) {
      account = nextAccount || {};
      var secured = !!account.is_secured;
      if (!secured) { panel = "overview"; }
      if (secured && (pendingIntent === 2 || pendingIntent === 3 || pendingIntent === 9)) { panel = "overview"; }
      if (secured && (pendingIntent === 12 || pendingIntent === 13)) { panel = "passkeys"; }
      pendingIntent = null;
      heading.textContent = !secured ? "Save your progress" :
        panel === "rename" ? "Edit display name" :
        panel === "username" ? "Edit username" :
        panel === "password" ? "Change password" :
        panel === "passkey-name" ? (pendingPasskeyRequest ? "Name new passkey" : "Rename passkey") :
        panel === "sessions" ? "Sessions" :
        panel === "passkeys" ? "Passkeys" :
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
      passkeyNameInput.hidden = !secured || panel !== "passkey-name";
      managementActions.hidden = !secured || panel !== "overview";
      sessionsView.hidden = !secured || panel !== "sessions";
      passkeysView.hidden = !secured || panel !== "passkeys";
      deleteConfirm.hidden = !secured || panel !== "delete";
      securedActions.hidden = !secured || panel === "overview" || panel === "delete";
      cancel.hidden = secured && panel !== "overview";
      cancel.textContent = secured ? "Close" : "Cancel";
      securedPrimary.textContent = panel === "rename" ? "Save name" :
        panel === "username" ? "Save username" :
        panel === "password" ? "Change password" : "Refresh";
      if (panel === "passkey-name") { securedPrimary.textContent = "Save passkey"; }
      securedBack.textContent = panel === "passkey-name" ? "Cancel" : "Back";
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
      if (passkeyList && passkeyList.passkeys) {
        passkeysList.textContent = "";
        passkeyList.passkeys.forEach(function (passkey) {
          var row = document.createElement("div");
          row.className = "fg-account-passkey";
          var details = document.createElement("div");
          var name = document.createElement("strong");
          name.textContent = passkey.name || "Passkey";
          var dates = document.createElement("span");
          dates.textContent = "Added " + lastSeen(passkey.created_at) +
            (passkey.last_used_at ? " · Last used " + lastSeen(passkey.last_used_at) : "");
          details.appendChild(name);
          details.appendChild(dates);
          var controls = document.createElement("div");
          controls.className = "fg-account-passkey-controls";
          var renamePasskey = actionButton("Rename", "fg-account-secondary", function () {
            editingPasskeyId = passkey.id;
            pendingPasskeyRequest = null;
            passkeyNameInput.value = passkey.name || "Passkey";
            openPanel("passkey-name", passkeyNameInput);
          });
          var removePasskey = actionButton("Remove", "fg-account-danger", function () {
            sendIntent(13, { credential_id: passkey.id });
          });
          controls.appendChild(renamePasskey);
          controls.appendChild(removePasskey);
          row.appendChild(details);
          row.appendChild(controls);
          passkeysList.appendChild(row);
        });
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
    panel === "password" ? currentPassword : panel === "passkey-name" ? passkeyNameInput : displayNameInput;
      if (!target.hidden) { target.focus(); }
    };

    window.fgAccountFormUpdate = function (nextAccountJson, sessionsJson, passkeysJson, message) {
      if (closed) { return; }
      var nextAccount = {};
      var sessionList = null;
      var passkeyList = null;
      try { nextAccount = JSON.parse(nextAccountJson || "{}"); } catch (e) {}
      try { sessionList = sessionsJson ? JSON.parse(sessionsJson) : null; } catch (e) {}
      try { passkeyList = passkeysJson ? JSON.parse(passkeysJson) : null; } catch (e) {}
      render(nextAccount, sessionList, passkeyList, message || "");
    };

    window.fgAccountFormNamePasskey = function (request) {
      if (closed) {
        send("OnPasskeyCancelled", "");
        return;
      }
      pendingPasskeyRequest = request;
      editingPasskeyId = null;
      passkeyNameInput.value = request.suggested_name || "Passkey";
      openPanel("passkey-name", passkeyNameInput);
    };

    window.fgAccountFormClose = function () {
      close();
      window.fgAccountFormFail = null;
      window.fgAccountFormUpdate = null;
      window.fgAccountFormClose = null;
      window.fgAccountFormNamePasskey = null;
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
		  var stored = navigator.credentials.store(new window.PasswordCredential({
            id: username.value,
            password: password.value,
            name: username.value
          }));
		  if (stored && typeof stored.catch === "function") stored.catch(function () {});
        } catch (e) { /* Chromium-only; Safari and Firefox use the submit heuristic */ }
      }

      send("OnAccountFormSubmitted", payload);
    });

    render(account, null, null, "");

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

  FgAccountFormUpdate: function (accountJsonPtr, sessionsJsonPtr, passkeysJsonPtr, messagePtr) {
    var accountJson = UTF8ToString(accountJsonPtr || 0);
    var sessionsJson = UTF8ToString(sessionsJsonPtr || 0);
    var passkeysJson = UTF8ToString(passkeysJsonPtr || 0);
    var message = UTF8ToString(messagePtr || 0);
    if (typeof window !== "undefined" && typeof window.fgAccountFormUpdate === "function") {
      window.fgAccountFormUpdate(accountJson, sessionsJson, passkeysJson, message);
    }
  },

  FgAccountFormClose: function () {
    if (typeof window !== "undefined" && typeof window.fgAccountFormClose === "function") {
      window.fgAccountFormClose();
    }
  },

  FgPasskeyGet__deps: ["$FgPasskeyRun"],
  FgPasskeyGet: function (objectNamePtr, challengeJsonPtr) {
    FgPasskeyRun(UTF8ToString(objectNamePtr), UTF8ToString(challengeJsonPtr), false);
  },

  FgPasskeyCreate__deps: ["$FgPasskeyRun"],
  FgPasskeyCreate: function (objectNamePtr, challengeJsonPtr) {
    FgPasskeyRun(UTF8ToString(objectNamePtr), UTF8ToString(challengeJsonPtr), true);
  },

  $FgPasskeyRun: function (objectName, challengeJson, create) {
  var send = function (method, payload) {
    try {
      if (typeof unityInstance !== "undefined" && unityInstance) unityInstance.SendMessage(objectName, method, payload || "");
      else if (typeof SendMessage === "function") SendMessage(objectName, method, payload || "");
    } catch (e) {}
  };
  var encode = function (value) {
    if (!value) return null;
    var bytes = new Uint8Array(value);
    var binary = "";
    for (var i = 0; i < bytes.length; i++) binary += String.fromCharCode(bytes[i]);
    return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
  };
  var decode = function (value) {
    var base64 = value.replace(/-/g, "+").replace(/_/g, "/");
    while (base64.length % 4) base64 += "=";
    var binary = atob(base64);
    var bytes = new Uint8Array(binary.length);
    for (var i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
    return bytes;
  };
  var fallbackOptions = function (options) {
    options.challenge = decode(options.challenge);
    if (options.user && options.user.id) options.user.id = decode(options.user.id);
    ["allowCredentials", "excludeCredentials"].forEach(function (name) {
      (options[name] || []).forEach(function (item) { item.id = decode(item.id); });
    });
    return options;
  };
  var credentialJSON = function (credential) {
    if (credential.toJSON) return credential.toJSON();
    var response = { clientDataJSON: encode(credential.response.clientDataJSON) };
    if (create) {
      response.attestationObject = encode(credential.response.attestationObject);
      if (credential.response.getTransports) response.transports = credential.response.getTransports();
    } else {
      response.authenticatorData = encode(credential.response.authenticatorData);
      response.signature = encode(credential.response.signature);
      response.userHandle = encode(credential.response.userHandle);
    }
    return {
      id: credential.id,
      rawId: encode(credential.rawId),
      type: credential.type,
      response: response,
      clientExtensionResults: credential.getClientExtensionResults(),
      authenticatorAttachment: credential.authenticatorAttachment || null
    };
  };
  var suggestedPasskeyName = function (credential) {
    var transports = [];
    if (credential.response && credential.response.getTransports) {
      transports = credential.response.getTransports() || [];
    }
    if (credential.authenticatorAttachment === "platform" || transports.indexOf("internal") >= 0) {
      return "This device";
    }
    if (transports.indexOf("hybrid") >= 0) return "Phone or tablet";
    if (transports.indexOf("usb") >= 0 || transports.indexOf("nfc") >= 0) return "Security key";
    return "Passkey";
  };
  try {
    if (!window.isSecureContext || !window.PublicKeyCredential || !navigator.credentials) {
      send("OnPasskeyFailed", "Passkeys are unavailable in this browser");
      return;
    }
    var challenge = JSON.parse(challengeJson);
    var wrapper = challenge.options || {};
    var publicKey = wrapper.publicKey || wrapper;
    var parser = create ? PublicKeyCredential.parseCreationOptionsFromJSON : PublicKeyCredential.parseRequestOptionsFromJSON;
    publicKey = parser ? parser.call(PublicKeyCredential, publicKey) : fallbackOptions(publicKey);
    var operation = create ? navigator.credentials.create({ publicKey: publicKey }) : navigator.credentials.get({ publicKey: publicKey });
    operation.then(function (credential) {
      var request = { ceremony_id: challenge.ceremony_id, credential: credentialJSON(credential) };
      if (create && typeof window.fgAccountFormNamePasskey === "function") {
        request.suggested_name = suggestedPasskeyName(credential);
        window.fgAccountFormNamePasskey(request);
      } else {
        send("OnPasskeyCompleted", JSON.stringify(request));
      }
    }).catch(function (error) {
      send("OnPasskeyFailed", error && error.name === "NotAllowedError" ? "Passkey request was cancelled" : "Passkey verification failed");
    });
  } catch (error) {
    send("OnPasskeyFailed", "Could not start passkey verification");
  }
  }
});
