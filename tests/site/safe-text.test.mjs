import test from "node:test";
import assert from "node:assert/strict";
import { isSafeHttpUrl } from "../../site/js/safe-text.js";

test("only http and https URLs are treated as safe", () => {
  assert.equal(isSafeHttpUrl("https://github.com/dotnet/runtime"), true);
  assert.equal(isSafeHttpUrl("http://example.com"), true);
  assert.equal(isSafeHttpUrl("javascript:alert(1)"), false);
  assert.equal(isSafeHttpUrl("data:text/html,hi"), false);
  assert.equal(isSafeHttpUrl("/relative"), false);
});
