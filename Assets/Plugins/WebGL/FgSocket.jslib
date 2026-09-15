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
      var socket = new WebSocket(url, "fg.v1");
      Module.fgSocket = socket;
      socket.onopen = function () {
        if (Module.fgSocket === socket) { send("OnFgSocketOpen", ""); }
      };
      socket.onmessage = function (event) {
        if (Module.fgSocket === socket && typeof event.data === "string") {
          send("OnFgSocketMessage", event.data);
        }
      };
      socket.onerror = function () {
        if (Module.fgSocket === socket) { send("OnFgSocketClosed", "WebSocket error"); }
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

  FgSocketClose: function () {
    var socket = Module.fgSocket;
    Module.fgSocket = null;
    if (socket) { try { socket.close(1000, "client shutdown"); } catch (e) { } }
  }
});