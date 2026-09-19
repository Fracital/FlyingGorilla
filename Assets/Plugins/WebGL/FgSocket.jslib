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
      var socket = new WebSocket(url, ["fg.v2", "fg.v1"]);
      Module.fgSocket = socket;
      Module.fgSocketInbox = [];
      Module.fgSocketInboxBytes = 0;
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