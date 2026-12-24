import test from "node:test";
import assert from "node:assert/strict";
import { filterAndSort, scoreDocument, tokenize } from "../../site/js/search.js";

const categories = [
  { id: "gui", name: "GUI", parentId: null },
  { id: "gui-framework", name: "GUI - Framework", parentId: "gui" },
  { id: "api", name: "API", parentId: null }
];
const categoriesById = new Map(categories.map((category) => [category.id, category]));

const documents = [
  {
    id: "avalonia",
    name: "Avalonia",
    description: "Cross-platform UI framework",
    categories: ["GUI - Framework"],
    categoryIds: ["gui-framework"],
    tags: ["Free", "Proprietary"],
    owner: "avaloniaui",
    normalizedRepo: "github:avaloniaui/avalonia",
    status: "listed",
    maintenance: "active",
    archived: false,
    addedAt: "2026-12-23T19:17:18Z",
    sourceLine: 40
  },
  {
    id: "gtksharp",
    name: "Gtk#",
    description: "Gtk+ bindings",
    categories: ["GUI - Framework"],
    categoryIds: ["gui-framework"],
    tags: [],
    owner: "mono",
    normalizedRepo: "github:mono/gtk-sharp",
    status: "archived",
    maintenance: "no-longer-maintained",
    archived: true,
    addedAt: "2026-01-01T00:00:00Z",
    sourceLine: 41
  },
  {
    id: "alglib",
    name: "ALGLIB",
    description: "Numerical library",
    categories: ["Mathematics"],
    categoryIds: ["mathematics"],
    tags: ["Proprietary"],
    owner: "alglib.net",
    status: "dead",
    maintenance: "unknown",
    archived: false,
    addedAt: "2026-12-23T19:17:18Z",
    sourceLine: 50
  }
];

test("tokenize splits punctuation and keeps language tokens", () => {
  assert.deepEqual(tokenize("Gtk# UI"), ["gtk#", "ui"]);
});

test("search matches name, owner, category, tag, and description", () => {
  assert.ok(scoreDocument(documents[0], tokenize("avalonia")) > 0);
  assert.ok(scoreDocument(documents[0], tokenize("avaloniaui")) > 0);
  assert.ok(scoreDocument(documents[0], tokenize("framework")) > 0);
  assert.ok(scoreDocument(documents[0], tokenize("proprietary")) > 0);
  assert.ok(scoreDocument(documents[0], tokenize("cross-platform")) > 0);
  assert.equal(scoreDocument(documents[0], tokenize("zzzz")), 0);
});

test("parent GUI filter includes subcategory entries", () => {
  const matches = filterAndSort(documents, {
    categoryId: "gui",
    hideDead: true,
    categoriesById
  });
  assert.deepEqual(matches.map((doc) => doc.id).sort(), ["avalonia", "gtksharp"]);
});

test("multiple category filters match any selected category", () => {
  const matches = filterAndSort(documents, {
    categoryIds: ["gui", "mathematics"],
    hideDead: false,
    categoriesById
  });
  assert.deepEqual(matches.map((doc) => doc.id).sort(), ["alglib", "avalonia", "gtksharp"]);
});

test("dead entries are hidden by default and archived entries stay visible", () => {
  const matches = filterAndSort(documents, { hideDead: true, hideArchived: false, categoriesById });
  assert.deepEqual(matches.map((doc) => doc.id).sort(), ["avalonia", "gtksharp"]);
});

test("archived and dead entries can be hidden or shown", () => {
  const hidden = filterAndSort(documents, { hideDead: true, hideArchived: true, categoriesById });
  assert.deepEqual(hidden.map((doc) => doc.id), ["avalonia"]);

  const shown = filterAndSort(documents, { hideDead: false, hideArchived: false, categoriesById });
  assert.equal(shown.length, 3);
});

test("tag filters match license and commercial tags", () => {
  const matches = filterAndSort(documents, {
    tags: ["Proprietary"],
    hideDead: false,
    categoriesById
  });
  assert.deepEqual(matches.map((doc) => doc.id).sort(), ["alglib", "avalonia"]);
});

test("sort by name and recently added", () => {
  const byName = filterAndSort(documents, { hideDead: false, sort: "name", categoriesById });
  assert.deepEqual(byName.map((doc) => doc.name), ["ALGLIB", "Avalonia", "Gtk#"]);

  const byRecent = filterAndSort(documents, { hideDead: false, sort: "recent", categoriesById });
  assert.equal(byRecent.at(-1).id, "gtksharp");
});
