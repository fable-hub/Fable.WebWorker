// A worker that answers like a copy of the runtime with another protocol version.
self.addEventListener("message", (ev) => {
  self.postMessage({ fableWebWorker: 2, id: ev.data.id, kind: "ok", res: "answered with protocol version 2" });
});
