import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const page = await readFile(new URL("../app/page.tsx", import.meta.url), "utf8");
const styles = await readFile(new URL("../app/globals.css", import.meta.url), "utf8");

test("welcome page retains the approved foundation content without technology-about content", () => {
  assert.match(page, /A clearer path to/);
  assert.match(page, /Assistant features are not available yet/);
  assert.doesNotMatch(page, /Built with intention|Next\.js · TypeScript|architecture-grid/);
});

test("welcome text uses staggered entrance animation", () => {
  assert.match(styles, /@keyframes welcome-rise/);
  assert.match(styles, /\.hero-copy \.eyebrow\{animation-delay:\.08s\}/);
  assert.match(styles, /\.hero h1\{animation-delay:\.2s\}/);
  assert.match(styles, /\.hero-description\{animation-delay:\.34s\}/);
  assert.match(styles, /\.hero-footnote\{animation-delay:\.48s\}/);
});

test("reduced-motion preference disables the welcome animation", () => {
  const mediaStart = styles.indexOf("@media(prefers-reduced-motion:reduce)");
  assert.notEqual(mediaStart, -1, "reduced-motion media query exists");
  const mediaEnd = styles.indexOf("}.hero{", mediaStart);
  assert.match(styles.slice(mediaStart, mediaEnd), /animation:none!important/);
});
