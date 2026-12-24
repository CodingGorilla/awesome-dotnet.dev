import test from "node:test";
import assert from "node:assert/strict";
import { displayTag, stripCatalogBracketTags } from "../../site/js/catalog-tags.js";

test("stored $ tags display as Commercial", () => {
  assert.equal(displayTag("$"), "Commercial");
  assert.equal(displayTag("Proprietary"), "Proprietary");
});

test("catalog bracket tags are stripped without removing ordinary links", () => {
  assert.equal(
    stripCatalogBracketTags("Cloud logging. **[[Free for OSS](https://elmah.io/sponsorship/opensource)]** **[$]**"),
    "Cloud logging."
  );
  assert.equal(
    stripCatalogBracketTags("Cross-platform UI. **[Free][Proprietary]** See [docs](https://docs.avaloniaui.net/)."),
    "Cross-platform UI. See [docs](https://docs.avaloniaui.net/)."
  );
  assert.equal(
    stripCatalogBracketTags("Supports Linux **[Proprietary]** and **[Free Edition]**"),
    "Supports Linux"
  );
});
