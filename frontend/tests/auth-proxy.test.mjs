import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import path from "node:path";
import Module from "node:module";
import test from "node:test";
import ts from "typescript";
import { fileURLToPath } from "node:url";

const routePath = fileURLToPath(new URL("../app/api/auth/[...action]/route.ts", import.meta.url));
process.env.API_BASE_URL = "http://api.example.test";
const routeSource = await readFile(routePath, "utf8");
const compiled = ts.transpileModule(routeSource, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2020 } }).outputText;
const routeModule = new Module(routePath);
routeModule.filename = routePath;
routeModule.paths = Module._nodeModulePaths(path.dirname(routePath));
routeModule._compile(compiled, routePath);
const { POST } = routeModule.exports;
const context = action => ({ params: Promise.resolve({ action: [action] }) });
const originalFetch = globalThis.fetch;
const originalNodeEnv = process.env.NODE_ENV;

test("register stores the refresh token in an HttpOnly Secure cookie and exposes only the access token", async () => {
  process.env.NODE_ENV = "production";
  globalThis.fetch = async (url, init) => {
    assert.equal(String(url), "http://api.example.test/api/v1/auth/register");
    assert.equal(init.method, "POST");
    assert.deepEqual(JSON.parse(init.body), { email: "person@example.test", password: "a-secure-password" });
    return Response.json({ accessToken: "short-token", refreshToken: "long-token", accessTokenExpiresAt: "2030-01-01T00:15:00Z" }, { status: 201 });
  };
  try {
    process.env.API_BASE_URL = "http://api.example.test";
    const request = new Request("http://localhost/api/auth/register", {
      method: "POST", headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ email: "person@example.test", password: "a-secure-password" }),
    });
    const response = await POST(request, context("register"));
    assert.equal(response.status, 201);
    assert.deepEqual(await response.json(), { accessToken: "short-token", accessTokenExpiresAt: "2030-01-01T00:15:00Z" });
    const cookie = response.headers.get("set-cookie");
    assert.match(cookie, /mediassist\.refresh=long-token/);
    assert.match(cookie, /HttpOnly/);
    assert.match(cookie, /SameSite=Lax/);
    assert.match(cookie, /Secure/);
    assert.match(cookie, /Path=\/api\/auth/);
  } finally {
    globalThis.fetch = originalFetch;
    if (originalNodeEnv === undefined) delete process.env.NODE_ENV; else process.env.NODE_ENV = originalNodeEnv;
    delete process.env.API_BASE_URL;
  }
});

test("development auth responses still mark the refresh cookie Secure", async () => {
  process.env.NODE_ENV = "development";
  globalThis.fetch = async () => Response.json({ accessToken: "short-token", refreshToken: "long-token", accessTokenExpiresAt: "2030-01-01T00:15:00Z" });
  try {
    const request = new Request("http://localhost/api/auth/login", {
      method: "POST", headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ email: "person@example.test", password: "a-secure-password" }),
    });
    const response = await POST(request, context("login"));
    assert.equal(response.status, 200);
    assert.match(response.headers.get("set-cookie"), /HttpOnly/);
    assert.match(response.headers.get("set-cookie"), /SameSite=Lax/);
    assert.match(response.headers.get("set-cookie"), /Secure/);
  } finally {
    globalThis.fetch = originalFetch;
    if (originalNodeEnv === undefined) delete process.env.NODE_ENV; else process.env.NODE_ENV = originalNodeEnv;
  }
});

test("refresh rotates its HttpOnly credential without putting it in the returned JSON", async () => {
  globalThis.fetch = async (_url, init) => {
    assert.deepEqual(JSON.parse(init.body), { refreshToken: "old-refresh" });
    return Response.json({ accessToken: "new-access", refreshToken: "new-refresh", accessTokenExpiresAt: "2030-01-01T00:15:00Z" });
  };
  try {
    const request = new Request("http://localhost/api/auth/refresh", { method: "POST", headers: { cookie: "mediassist.refresh=old-refresh" } });
    const response = await POST(request, context("refresh"));
    assert.equal(response.status, 200);
    assert.deepEqual(await response.json(), { accessToken: "new-access", accessTokenExpiresAt: "2030-01-01T00:15:00Z" });
    assert.match(response.headers.get("set-cookie"), /mediassist\.refresh=new-refresh/);
  } finally { globalThis.fetch = originalFetch; }
});

test("logout sends the cookie-held token to the authenticated backend and expires the browser cookie", async () => {
  globalThis.fetch = async (url, init) => {
    assert.equal(String(url), "http://api.example.test/api/v1/auth/logout");
    assert.equal(init.headers.Authorization, "Bearer short-access");
    assert.deepEqual(JSON.parse(init.body), { refreshToken: "active-refresh" });
    return new Response(null, { status: 204 });
  };
  try {
    process.env.API_BASE_URL = "http://api.example.test";
    const request = new Request("http://localhost/api/auth/logout", {
      method: "POST", headers: { cookie: "mediassist.refresh=active-refresh", authorization: "Bearer short-access" },
    });
    const response = await POST(request, context("logout"));
    assert.equal(response.status, 204);
    assert.match(response.headers.get("set-cookie"), /Max-Age=0/);
  } finally {
    globalThis.fetch = originalFetch;
    delete process.env.API_BASE_URL;
  }
});
