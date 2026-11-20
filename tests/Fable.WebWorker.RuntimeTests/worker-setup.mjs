// Installs the globals of a dedicated worker before the runtime module loads, so that the runtime
// sees a worker scope. The stub records what the runtime registers and posts.
class DedicatedWorkerGlobalScope {
  constructor() {
    this.listeners = [];
    this.messages = [];
    this.transfers = [];
    this.failNext = 0;
  }

  addEventListener(type, fn) {
    this.listeners.push({ type, fn });
  }

  postMessage(message, options) {
    if (this.failNext > 0) {
      this.failNext--;
      throw new Error("post failed");
    }
    this.messages.push(message);
    this.transfers.push(options?.transfer);
  }
}

globalThis.DedicatedWorkerGlobalScope = DedicatedWorkerGlobalScope;
globalThis.self = new DedicatedWorkerGlobalScope();

/** Forgets the handlers, the ambiguous mark and the recorded messages. The listener stays installed. */
globalThis.resetWorkerStubs = () => {
  const state = globalThis[Symbol.for("Fable.WebWorker")];
  state.handlers.clear();
  state.workerAmbiguous = false;
  globalThis.self.messages.length = 0;
  globalThis.self.transfers.length = 0;
  globalThis.self.failNext = 0;
};
