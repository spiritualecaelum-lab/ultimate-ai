"use strict";
const vm = require("node:vm");
const fs = require("node:fs");
const path = require("node:path");
const assert = require("node:assert/strict");
const read = file => fs.readFileSync(path.join(__dirname, "..", file), "utf8");
const native = read("src/BenchmarkEntryAdapter.cs");
assert.ok(native.includes("74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db") && native.includes("6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e"), "Expected the accepted public pair.");
const elements = new Map(), sent = [];
function element() {
  return {hidden: false, disabled: false, children: [], events: {},
    addEventListener(name, callback) { this.events[name] = callback; },
    replaceChildren() { this.children = []; },
    appendChild(child) { this.children.push(child); }};
}
const webview = element(), window = element(), document = element();
webview.postMessage = message => sent.push(message);
window.chrome = {webview};
document.getElementById = id => {
  if (!elements.has(id)) elements.set(id, element());
  return elements.get(id);
};
document.createElement = element;
let sequence = 0;
const crypto = {getRandomValues: bytes => bytes.fill(++sequence)};
class MutationObserver { observe() {} }
vm.runInNewContext(read("src/ui/benchmark-settings.js"),
  {window, document, MutationObserver, Uint8Array, crypto});
const button = name => document.getElementById("benchmark-settings-" + name);
const response = (type, state, request = sent.at(-1).request) => {
  webview.events.message({data: {request, type, state}});
};
response("benchmarkViewStatus", "noVerifiedPair");
assert.match(button("status").textContent, /not enabled/);
assert.equal(button("controls").hidden, true);
button("run").events.click();

assert.deepEqual(sent.map(x => x.type), ["benchmarkViewStatus"]);

// Exercise the qualified view with synthetic native responses. No runtime/models are loaded.
response("benchmarkViewStatus", "ready");
assert.equal(button("controls").hidden, false);
button("run").events.click();
const first = sent.at(-1).request;
assert.equal(sent.at(-1).type, "benchmarkViewRun");
response("benchmarkViewResult", "Denied");
assert.equal(button("run").disabled, true, "wait for fresh native status");

assert.deepEqual(sent.slice(-2).map(x => x.type), ["benchmarkViewLeave", "benchmarkViewStatus"]);
assert.equal(sent.at(-2).request, first);
assert.notEqual(sent.at(-1).request, first);
response("benchmarkViewStatus", "ready", first);
assert.equal(button("run").disabled, true, "stale responses cannot activate fresh authorization");
response("benchmarkViewStatus", "ready");
button("run").events.click();
response("benchmarkViewResult", "Quarantined");
assert.equal(button("run").disabled, true);
assert.match(button("status").textContent, /No result or restart is allowed/, "uncertain teardown must remain fail closed");
console.log("PASS: public Compare stays off; retry gets new ticket; stale tickets and quarantine fail closed.");
