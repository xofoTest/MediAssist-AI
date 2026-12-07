import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import { validateLogin, validateRegistration } from "../lib/validation.mjs";

const root = new URL("../", import.meta.url);
const landing = await readFile(new URL("app/page.tsx", root), "utf8");
const flows = await readFile(new URL("components/mediassist.tsx", root), "utf8");
const api = await readFile(new URL("lib/api.ts", root), "utf8");

test("landing experience offers account and health-workflow links with a medical disclaimer", () => {
  assert.match(landing, /LandingPage/);
  assert.match(flows, /href="\/register"/);
  assert.match(flows, /href="\/login"/);
  assert.match(flows, /href="\/chat"/);
  assert.match(flows, /href="\/symptoms"/);
  assert.match(flows, /href="\/history"/);
  assert.match(flows, /not a diagnosis or a substitute for professional medical advice/i);
});

test("account forms validate registration and use the backend authentication endpoints", () => {
  assert.match(flows, /validateRegistration\(email, password, confirm\)/);
  assert.match(flows, /validateLogin\(email, password\)/);
  assert.match(api, /authAction\("register"/);
  assert.match(api, /authAction\("login"/);
});

test("account validation rejects invalid email, short password, mismatch and missing login password", () => {
  assert.equal(validateRegistration("not-an-email", "long-enough-password", "long-enough-password"), "Enter a valid email address.");
  assert.equal(validateRegistration("person@example.test", "short", "short"), "Use a password with at least 12 characters.");
  assert.equal(validateRegistration("person@example.test", "long-enough-password", "different-password"), "Your passwords do not match.");
  assert.equal(validateLogin("person@example.test", ""), "Enter your password.");
  assert.equal(validateRegistration("person@example.test", "long-enough-password", "long-enough-password"), "");
});

test("signed-in health workflows use authenticated API services and cookie-backed protected sessions", () => {
  assert.match(flows, /api\.me\(\)/);
  assert.match(api, /Authorization.*Bearer/);
  assert.match(api, /\/chat\/conversations/);
  assert.match(api, /\/symptoms\/sessions/);
  assert.match(api, /\/api\/auth\/refresh/);
  assert.match(api, /mediassist\.access/);
  assert.doesNotMatch(api, /mediassist\.refresh|localStorage/);
  assert.match(flows, /Delete this saved item\?/);
  assert.match(flows, /role="alert"/);
});
