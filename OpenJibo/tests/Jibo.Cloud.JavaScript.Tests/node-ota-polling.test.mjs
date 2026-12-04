import assert from "node:assert/strict";
import { EventEmitter } from "node:events";
import { readFileSync } from "node:fs";
import path from "node:path";
import { Readable } from "node:stream";
import test from "node:test";
import { fileURLToPath } from "node:url";
import vm from "node:vm";
import crypto from "node:crypto";

const serverFile = new URL("../../src/Jibo.Cloud/node/open-jibo-link.js", import.meta.url);
const serverSource = readFileSync(serverFile, "utf8");

function createOfflineClient() {
  let handleRequest;
  const dependencies = {
    os: { tmpdir: () => "." },
    child_process: {},
    fs: { readFileSync: () => Buffer.alloc(0), mkdirSync() {}, writeFileSync() {} },
    path,
    https: {
      createServer(_options, handler) {
        handleRequest = handler;
        return { on() {}, listen() {} };
      }
    },
    tls: {},
    crypto,
    ws: { WebSocketServer: EventEmitter }
  };

  vm.runInNewContext(serverSource, {
    require(name) {
      assert.ok(Object.hasOwn(dependencies, name), "Unexpected dependency: " + name);
      return dependencies[name];
    },
    process: { env: {} },
    Buffer,
    __dirname: path.dirname(fileURLToPath(serverFile)),
    console: { log() {}, error(...args) { assert.fail(args.join(" ")); } }
  }, { filename: serverFile.pathname });

  return async (operation, body) => {
    const request = Readable.from([Buffer.from(body)]);
    request.headers = { host: "api.jibo.com", "x-amz-target": "Update_20160725." + operation };
    request.method = "POST";
    request.url = "/";
    const response = {};
    await handleRequest(request, {
      writeHead(status) { response.status = status; },
      end(text) { response.body = text ? JSON.parse(text) : text; }
    });
    return response;
  };
}

async function populatedClient() {
  const request = createOfflineClient();
  for (const [subsystem, toVersion, filter] of [
    ["different", "8.0.0", "lab"],
    ["startup", "0.2.0", "lab"],
    ["startup", "0.3.0", "lab"],
    ["startup", "0.4.0", "other"],
    ["all", "9.0.0", "lab"],
    ["*", "9.0.0", "lab"]
  ]) {
    const created = await request("CreateUpdate", JSON.stringify({ subsystem, toVersion, filter }));
    assert.equal(created.status, 200);
  }
  return request;
}

test("versioned OTA polls return no offers without an unambiguous scope", async (t) => {
  const request = await populatedClient();
  const rejected = {
    empty: "",
    malformed: "{",
    null: "null",
    nonObject: '[{"subsystem":"startup","fromVersion":"0.1.0"}]',
    noFields: "{}",
    absentSubsystem: '{"fromVersion":"0.1.0"}',
    absentVersion: '{"subsystem":"startup"}',
    blankSubsystem: '{"subsystem":" ","fromVersion":"0.1.0"}',
    blankVersion: '{"subsystem":"startup","fromVersion":"\\u0085"}',
    nonStringSubsystem: '{"subsystem":true,"fromVersion":"0.1.0"}',
    nonStringVersion: '{"subsystem":"startup","fromVersion":1}',
    wildcardAll: '{"subsystem":"all","fromVersion":"0.1.0"}',
    paddedWildcard: '{"subsystem":" AlL ","fromVersion":"0.1.0"}',
    wildcardStar: '{"subsystem":"*","fromVersion":"0.1.0"}',
    emptyFilter: '{"subsystem":"startup","fromVersion":"0.1.0","filter":""}',
    nonStringFilter: '{"subsystem":"startup","fromVersion":"0.1.0","filter":false}',
    repeatedSubsystem: '{"subsystem":"different","subsystem":"startup","fromVersion":"0.1.0"}',
    repeatedEscapedVersion: '{"subsystem":"startup","fromVersion":"8.0.0","from\\u0056ersion":"0.1.0"}',
    repeatedFilter: '{"subsystem":"startup","fromVersion":"0.1.0","filter":null,"filter":null}'
  };
  for (const [label, body] of Object.entries(rejected)) {
    await t.test(label, async () => {
      assert.deepEqual(await request("ListUpdatesFrom", body), { status: 200, body: [] });
      assert.deepEqual(await request("GetUpdateFrom", body), { status: 204, body: "" });
    });
  }
});

test("scoped OTA polls preserve compatibility matching and ignore nested names", async () => {
  const request = await populatedClient();
  const body = '{"note":[{"subsystem":"fake","value":"\\"filter\\": [}"}],'
    + '"subsystem":"startup","fromVersion":"0.2.0","filter":"lab"}';
  const list = await request("ListUpdatesFrom", body);
  assert.equal(list.status, 200);
  assert.deepEqual(list.body.map((offer) => offer.toVersion), ["0.3.0"]);
  assert.deepEqual(await request("GetUpdateFrom", body), { status: 200, body: list.body[0] });

  const scope = { subsystem: "startup", fromVersion: "0.2.0" };
  for (const query of [scope, { ...scope, filter: null }]) {
    const unfiltered = await request("ListUpdatesFrom", JSON.stringify(query));
    assert.equal(unfiltered.status, 200);
    assert.deepEqual(unfiltered.body.map((offer) => offer.toVersion), ["0.3.0", "0.4.0"]);
  }
  assert.deepEqual(
    await request("GetUpdateFrom", JSON.stringify({ ...scope, fromVersion: "0.4.0" })),
    { status: 204, body: "" }
  );
});

test("unversioned catalog retains its existing listing behavior", async () => {
  const request = await populatedClient();
  const catalog = await request("ListUpdates", "{}");
  assert.equal(catalog.status, 200);
  assert.deepEqual(catalog.body.map((offer) => offer.toVersion), [
    "8.0.0", "0.2.0", "0.3.0", "0.4.0", "9.0.0", "9.0.0"
  ]);
});
