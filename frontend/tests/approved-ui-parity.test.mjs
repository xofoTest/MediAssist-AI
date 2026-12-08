import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const root = new URL("../", import.meta.url);
const [approvedStyles, appStyles, components, layout] = await Promise.all([
  readFile(new URL("../.xofo/approved-ui/v1/styles.css", root), "utf8"),
  readFile(new URL("app/globals.css", root), "utf8"),
  readFile(new URL("components/mediassist.tsx", root), "utf8"),
  readFile(new URL("app/layout.tsx", root), "utf8"),
]);

test("the Next.js landing page uses the approved stylesheet's layout hooks and icon variants", () => {
  assert.match(appStyles, /\.xofo\/approved-ui\/v1\/styles\.css/);
  for (const selector of [".shell{", ".landing-hero{", ".visual-orbit", ".card-kicker", ".feature-icon.amber", ".feature-icon.lavender"]) {
    assert.ok(approvedStyles.includes(selector), `approved UI selector ${selector} should exist`);
  }
  for (const className of ["site-header shell", "landing-hero shell", "visual-orbit orbit-one", "card-kicker", "feature-icon", "site-footer shell"]) {
    assert.ok(components.includes(className), `application should keep approved UI class ${className}`);
  }
  assert.match(components, /className="brand-mark"[^>]*>✳<\/span>/);
});

test("the app applies the approved blue palette and readable offline Inter-first typography", () => {
  assert.match(layout, /<body className="app-font">/);
  assert.match(appStyles, /--font-ui:\s*Inter,-apple-system,BlinkMacSystemFont,"Segoe UI",sans-serif/);
  assert.match(appStyles, /body\.app-font\{[^}]*font:16px\/1\.65 var\(--font-ui\)/);
  assert.match(approvedStyles, /--blue:#245ca8/);
  assert.match(appStyles, /\.loading-state\{[^}]*font-size:12px/);
  assert.match(appStyles, /\.response-details\{[^}]*font-size:12px/);
  assert.match(appStyles, /\.response-disclaimer\{[^}]*font-size:11px/);
});

test("the chat's urgent-care guidance is rendered independently before conversation loading and AI requests", () => {
  const chat = components.slice(components.indexOf("function ChatExperience()"), components.indexOf("export function ConversationList"));
  assert.ok(chat.indexOf("<EmergencyAlert />") < chat.indexOf('className="chat-layout"'));
  assert.match(components, /This service is not monitored, and automated warnings may miss emergencies/);
});

test("the symptom workflow displays urgent-care guidance beside the form before an analysis result", () => {
  const symptoms = components.slice(components.indexOf("function SymptomExperience()"), components.indexOf("export function SymptomResult"));
  assert.ok(symptoms.indexOf("When to seek help") < symptoms.indexOf("{loading &&"));
  assert.ok(symptoms.indexOf("When to seek help") < symptoms.indexOf("{result &&"));
  assert.match(symptoms, /If symptoms are severe, rapidly worsening, or feel urgent, seek medical care right away/);
});
