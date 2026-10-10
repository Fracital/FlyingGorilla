mergeInto(LibraryManager.library, {
  FgSocketConnect: function (objectNamePtr, urlPtr) {
    var objectName = UTF8ToString(objectNamePtr);
    var url = UTF8ToString(urlPtr);
    var send = function (method, value) {
      try {
        if (typeof unityInstance !== "undefined" && unityInstance) {
          unityInstance.SendMessage(objectName, method, value || "");
        } else if (typeof SendMessage === "function") {
          SendMessage(objectName, method, value || "");
        }
      } catch (e) { }
    };

    try {
      if (Module.fgSocket) {
        try { Module.fgSocket.close(1000, "reconnect"); } catch (e) { }
      }
      Module.fgSocketInbox = [];
      Module.fgSocketInboxBytes = 0;

      // Adopt a socket the page opened before Unity booted when it targets the
      // same URL; this avoids a second handshake.
      var early = (typeof window !== "undefined") ? window.__fgEarlySocket : null;
      if (early && early.socket && early.url === url &&
          (early.socket.readyState === WebSocket.CONNECTING || early.socket.readyState === WebSocket.OPEN)) {
        window.__fgEarlySocket = null;
        var earlySocket = early.socket;
        var earlyInbox = early.inbox || [];
        // Replace the page-load handler before replaying buffered messages so
        // none are double-counted.
        earlySocket.onmessage = null;
        Module.fgSocket = earlySocket;
        earlySocket.onopen = function () {
          if (Module.fgSocket === earlySocket) { send("OnFgSocketOpen", earlySocket.protocol || ""); }
        };
        earlySocket.onmessage = function (event) {
          if (Module.fgSocket !== earlySocket) { return; }
          if (event.data instanceof ArrayBuffer) {
            var message = new Uint8Array(event.data);
            if (message.length > 65536) {
              earlySocket.close(4009, "message too large");
              return;
            }
            if (Module.fgSocketInbox.length >= 64 || Module.fgSocketInboxBytes + message.length > 4194304) {
              earlySocket.close(4008, "receive queue full");
              return;
            }
            Module.fgSocketInbox.push(message);
            Module.fgSocketInboxBytes += message.length;
          } else if (typeof event.data === "string") {
            send("OnFgSocketMessage", event.data);
          }
        };
        earlySocket.onerror = function () {
          if (Module.fgSocket === earlySocket) {
            Module.fgSocket = null;
            Module.fgSocketInbox = [];
            Module.fgSocketInboxBytes = 0;
            try { earlySocket.close(); } catch (e) { }
            send("OnFgSocketClosed", "WebSocket error");
          }
        };
        earlySocket.onclose = function (event) {
          if (Module.fgSocket === earlySocket) {
            Module.fgSocket = null;
            send("OnFgSocketClosed", event.reason || ("WebSocket closed (" + event.code + ")"));
          }
        };
        // If the socket finished opening before Unity attached, announce it now.
        if (earlySocket.readyState === WebSocket.OPEN) { send("OnFgSocketOpen", earlySocket.protocol || ""); }
        // Replay anything buffered before Unity attached.
        for (var i = 0; i < earlyInbox.length; i++) {
          var buffered = earlyInbox[i];
          if (buffered instanceof ArrayBuffer) {
            var bufferedMessage = new Uint8Array(buffered);
            if (Module.fgSocketInbox.length < 64 && Module.fgSocketInboxBytes + bufferedMessage.length <= 4194304) {
              Module.fgSocketInbox.push(bufferedMessage);
              Module.fgSocketInboxBytes += bufferedMessage.length;
            }
          } else if (typeof buffered === "string") {
            send("OnFgSocketMessage", buffered);
          }
        }
        return 1;
      }
      if (early && early.socket) {
        // Pre-opened socket is unusable (wrong URL or already closed); drop it.
        try { early.socket.close(1000, "superseded"); } catch (e) { }
        if (typeof window !== "undefined") window.__fgEarlySocket = null;
      }

      var socket = new WebSocket(url, ["fg.v2", "fg.v1"]);
      Module.fgSocket = socket;
      socket.binaryType = "arraybuffer";
      socket.onopen = function () {
        if (Module.fgSocket === socket) { send("OnFgSocketOpen", socket.protocol || ""); }
      };
      socket.onmessage = function (event) {
        if (Module.fgSocket !== socket) { return; }
        if (event.data instanceof ArrayBuffer) {
          var message = new Uint8Array(event.data);
          if (message.length > 65536) {
            socket.close(4009, "message too large");
            return;
          }
          if (Module.fgSocketInbox.length >= 64 || Module.fgSocketInboxBytes + message.length > 4194304) {
            socket.close(4008, "receive queue full");
            return;
          }
          Module.fgSocketInbox.push(message);
          Module.fgSocketInboxBytes += message.length;
        } else if (typeof event.data === "string") {
          send("OnFgSocketMessage", event.data);
        }
      };
      socket.onerror = function () {
        if (Module.fgSocket === socket) {
          Module.fgSocket = null;
          Module.fgSocketInbox = [];
          Module.fgSocketInboxBytes = 0;
          try { socket.close(); } catch (e) { }
          send("OnFgSocketClosed", "WebSocket error");
        }
      };
      socket.onclose = function (event) {
        if (Module.fgSocket === socket) {
          Module.fgSocket = null;
          send("OnFgSocketClosed", event.reason || ("WebSocket closed (" + event.code + ")"));
        }
      };
      return 1;
    } catch (e) {
      Module.fgSocket = null;
      send("OnFgSocketClosed", e && e.message ? e.message : "Cannot open WebSocket");
      return 0;
    }
  },

  FgSocketSend: function (messagePtr) {
    var socket = Module.fgSocket;
    if (!socket || socket.readyState !== WebSocket.OPEN) { return 0; }
    try { socket.send(UTF8ToString(messagePtr)); return 1; }
    catch (e) { return 0; }
  },

  FgSocketSendBinary: function (messagePtr, messageLength) {
    var socket = Module.fgSocket;
    if (!socket || socket.readyState !== WebSocket.OPEN || messageLength <= 0) { return 0; }
    try {
      socket.send(HEAPU8.slice(messagePtr, messagePtr + messageLength));
      return 1;
    } catch (e) { return 0; }
  },

  FgSocketReceiveBinary: function (targetPtr, targetCapacity) {
    var inbox = Module.fgSocketInbox;
    if (!inbox || inbox.length === 0) { return 0; }
    var message = inbox[0];
    if (message.length > targetCapacity) { return -message.length; }
    HEAPU8.set(message, targetPtr);
    inbox.shift();
    Module.fgSocketInboxBytes -= message.length;
    return message.length;
  },

  FgSocketIsOpen: function () {
    var socket = Module.fgSocket;
    return socket && socket.readyState === WebSocket.OPEN ? 1 : 0;
  },

  FgSocketClose: function () {
    var socket = Module.fgSocket;
    Module.fgSocket = null;
    Module.fgSocketInbox = [];
    Module.fgSocketInboxBytes = 0;
    if (socket) { try { socket.close(1000, "client shutdown"); } catch (e) { } }
  }
});