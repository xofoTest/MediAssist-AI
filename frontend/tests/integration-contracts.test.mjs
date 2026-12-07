import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const root = new URL("../", import.meta.url);
const [api, types, authRoute, flows] = await Promise.all([
  readFile(new URL("lib/api.ts", root), "utf8"),
  readFile(new URL("lib/types.ts", root), "utf8"),
  readFile(new URL("app/api/auth/[...action]/route.ts", root), "utf8"),
  readFile(new URL("components/mediassist.tsx", root), "utf8"),
]);

test("the shared API client maps chat, symptom, history and current-user operations to the versioned API", () => {
  for (const endpoint of ["/auth/me", "/chat/conversations", "/symptoms/sessions"]) assert.ok(api.includes(endpoint));
  for (const action of ["createConversation", "conversation", "messages", "sendMessage", "deleteConversation", "createSymptomSession", "addSymptom", "analyzeSymptoms", "deleteSymptomSession"]) {
    assert.match(api, new RegExp(`${action}:`));
  }
  assert.match(api, /NEXT_PUBLIC_API_BASE_URL/);
  assert.match(api, /signal\?: AbortSignal/);
  assert.match(api, /let refreshInFlight/);
});

test("refresh credentials stay in an HttpOnly cookie and JavaScript retains only the short-lived access token", () => {
  assert.match(authRoute, /HttpOnly; SameSite=Lax/);
  assert.match(authRoute, /SameSite=Lax; Secure/);
  assert.match(authRoute, /mediassist\.refresh/);
  assert.match(authRoute, /refreshCookie\(tokens\.refreshToken\)/);
  assert.match(authRoute, /forward\("logout"/);
  assert.doesNotMatch(api, /mediassist\.refresh|refreshToken/);
  assert.doesNotMatch(types, /refreshToken/);
});

test("dashboard recent activity stays loading until its requests settle", () => {
  const recentActivity = flows.slice(flows.indexOf("function RecentActivity()"), flows.indexOf("export function ChatPage()"));
  assert.match(recentActivity, /useState\(true\)/);
  assert.match(recentActivity, /finally\(\(\) => \{ if \(!controller\.signal\.aborted\) setLoading\(false\); \}\)/);
  assert.match(recentActivity, /loading \? <LoadingState label="Loading recent activity…" \/>/);
});

test("chat and symptom workflows expose loading, server validation errors, and duplicate-submit protection", () => {
  assert.match(flows, /sendingLock\.current/);
  assert.match(flows, /submissionLock\.current/);
  assert.match(flows, /controller\.abort\(\)/);
  assert.match(flows, /Enter a symptom and choose how long/);
  assert.match(flows, /await api\.sendMessage/);
  assert.match(flows, /await api\.analyzeSymptoms/);
  assert.match(flows, /response\.warningSigns/);
});
