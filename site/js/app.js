import { createExternalLink, renderCatalogText } from "./safe-text.js";
import { collectTags, filterAndSort } from "./search.js";
import { displayTag, stripCatalogBracketTags } from "./catalog-tags.js";

const state = {
  documents: [],
  categories: [],
  categoriesById: new Map(),
  query: "",
  categoryIds: [],
  tags: [],
  hideArchived: false,
  hideDead: true,
  sort: "name"
};

const els = {
  search: document.querySelector("#search"),
  sort: document.querySelector("#sort"),
  hideArchived: document.querySelector("#hide-archived"),
  hideDead: document.querySelector("#hide-dead"),
  categoryList: document.querySelector("#category-list"),
  tagList: document.querySelector("#tag-list"),
  results: document.querySelector("#results"),
  resultCount: document.querySelector("#result-count"),
  activeFilters: document.querySelector("#active-filters"),
  empty: document.querySelector("#empty-state"),
  status: document.querySelector("#load-status"),
  filterToggle: document.querySelector("#filter-toggle"),
  filters: document.querySelector("#filters")
};

function readStateFromUrl() {
  const params = new URLSearchParams(window.location.search);
  state.query = params.get("q") ?? "";
  const categories = params.get("categories") ?? params.get("category") ?? "";
  state.categoryIds = categories.split(",").map((id) => id.trim()).filter(Boolean);
  state.tags = (params.get("tags") ?? "").split(",").map((tag) => tag.trim()).filter(Boolean);
  state.sort = params.get("sort") === "recent" ? "recent" : "name";
  state.hideArchived = params.get("archived") === "hide";
  state.hideDead = params.get("dead") !== "show";
}

function writeStateToUrl() {
  const params = new URLSearchParams();
  if (state.query) params.set("q", state.query);
  if (state.categoryIds.length) params.set("categories", state.categoryIds.join(","));
  if (state.tags.length) params.set("tags", state.tags.join(","));
  if (state.sort !== "name") params.set("sort", state.sort);
  if (state.hideArchived) params.set("archived", "hide");
  if (!state.hideDead) params.set("dead", "show");

  const next = params.toString();
  const url = next ? `${window.location.pathname}?${next}` : window.location.pathname;
  window.history.replaceState(null, "", url);
}

function maintenanceLabel(value) {
  if (value === "active") return "Active";
  if (value === "no-longer-maintained") return "No longer maintained";
  return "Unknown";
}

function renderCategories() {
  els.categoryList.replaceChildren();

  const all = document.createElement("button");
  all.type = "button";
  all.className = "chip" + (state.categoryIds.length ? "" : " is-selected");
  all.textContent = "All categories";
  all.setAttribute("aria-pressed", String(state.categoryIds.length === 0));
  all.addEventListener("click", () => {
    state.categoryIds = [];
    render();
  });
  els.categoryList.appendChild(all);

  const counts = new Map();
  for (const doc of state.documents) {
    for (const id of doc.categoryIds ?? []) {
      counts.set(id, (counts.get(id) ?? 0) + 1);
    }
  }

  for (const category of state.categories.filter((item) => !item.parentId)) {
    const childIds = state.categories.filter((item) => item.parentId === category.id).map((item) => item.id);
    const count = (counts.get(category.id) ?? 0) + childIds.reduce((sum, id) => sum + (counts.get(id) ?? 0), 0);
    els.categoryList.appendChild(categoryButton(category, count, false));

    for (const child of state.categories.filter((item) => item.parentId === category.id)) {
      els.categoryList.appendChild(categoryButton(child, counts.get(child.id) ?? 0, true));
    }
  }
}

function categoryButton(category, count, nested) {
  const selected = state.categoryIds.includes(category.id);
  const button = document.createElement("button");
  button.type = "button";
  button.className = "chip category-chip" + (nested ? " is-nested" : "") + (selected ? " is-selected" : "");
  button.dataset.categoryId = category.id;
  button.setAttribute("aria-pressed", String(selected));

  const name = document.createElement("span");
  name.textContent = category.name;
  const tally = document.createElement("span");
  tally.className = "count";
  tally.textContent = String(count);
  button.append(name, tally);

  button.addEventListener("click", () => {
    state.categoryIds = selected
      ? state.categoryIds.filter((id) => id !== category.id)
      : [...state.categoryIds, category.id];
    render();
  });
  return button;
}

function renderTags() {
  els.tagList.replaceChildren();
  for (const { tag, count } of collectTags(state.documents)) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "chip" + (state.tags.includes(tag) ? " is-selected" : "");
    button.textContent = `${displayTag(tag)} (${count})`;
    button.setAttribute("aria-pressed", String(state.tags.includes(tag)));
    button.addEventListener("click", () => {
      state.tags = state.tags.includes(tag)
        ? state.tags.filter((item) => item !== tag)
        : [...state.tags, tag];
      render();
    });
    els.tagList.appendChild(button);
  }
}

function renderActiveFilters() {
  els.activeFilters.replaceChildren();
  const bits = [];
  for (const categoryId of state.categoryIds) {
    bits.push(state.categoriesById.get(categoryId)?.name ?? categoryId);
  }
  bits.push(...state.tags.map(displayTag));
  if (state.hideArchived) bits.push("Archived hidden");
  if (!state.hideDead) bits.push("Dead shown");

  if (!bits.length) {
    els.activeFilters.hidden = true;
    return;
  }

  els.activeFilters.hidden = false;
  for (const bit of bits) {
    const span = document.createElement("span");
    span.className = "active-filter";
    span.textContent = bit;
    els.activeFilters.appendChild(span);
  }
}

function renderResults(matches) {
  els.results.replaceChildren();
  els.empty.hidden = matches.length > 0;
  els.resultCount.textContent = matches.length === 1 ? "1 project" : `${matches.length} projects`;

  for (const doc of matches) {
    const article = document.createElement("article");
    article.className = "entry";
    article.id = doc.id;

    const header = document.createElement("div");
    header.className = "entry-header";

    const title = document.createElement("h2");
    title.appendChild(createExternalLink(doc.url, doc.name));
    header.appendChild(title);

    const badges = document.createElement("div");
    badges.className = "badges";
    badges.appendChild(catalogBadge(doc));
    for (const tag of doc.tags ?? []) {
      badges.appendChild(badge(displayTag(tag), "tag-badge"));
    }
    header.appendChild(badges);
    article.appendChild(header);

    const description = document.createElement("p");
    description.className = "description";
    renderCatalogText(description, stripCatalogBracketTags(doc.description));
    article.appendChild(description);

    const meta = document.createElement("p");
    meta.className = "meta";
    const metaParts = [];
    if (doc.owner) metaParts.push(doc.owner);
    if (doc.categories?.length) metaParts.push(doc.categories.join(", "));
    meta.textContent = metaParts.join(" · ");
    article.appendChild(meta);

    const report = document.createElement("p");
    report.className = "entry-report";
    const reportLink = document.createElement("a");
    reportLink.href = `/report/?id=${encodeURIComponent(doc.id)}`;
    reportLink.textContent = "Report a problem";
    report.appendChild(reportLink);
    article.appendChild(report);

    els.results.appendChild(article);
  }
}

function catalogBadge(doc) {
  if (doc.status === "dead") {
    return badge("Dead", "status-dead");
  }
  if (doc.archived || doc.status === "archived") {
    return badge("Archived", "status-archived");
  }
  return badge(maintenanceLabel(doc.maintenance), `maintenance-${doc.maintenance}`);
}

function badge(label, className) {
  const span = document.createElement("span");
  span.className = `badge ${className}`;
  span.textContent = label;
  return span;
}

function render() {
  els.search.value = state.query;
  els.sort.value = state.sort;
  els.hideArchived.checked = state.hideArchived;
  els.hideDead.checked = state.hideDead;
  renderCategories();
  renderTags();
  renderActiveFilters();

  const matches = filterAndSort(state.documents, {
    query: state.query,
    categoryIds: state.categoryIds,
    tags: state.tags,
    hideArchived: state.hideArchived,
    hideDead: state.hideDead,
    sort: state.sort,
    categoriesById: state.categoriesById
  });
  renderResults(matches);
  writeStateToUrl();
}

async function load() {
  try {
    const [indexResponse, categoriesResponse] = await Promise.all([
      fetch("/data/search-index.json"),
      fetch("/data/categories.json")
    ]);

    if (!indexResponse.ok || !categoriesResponse.ok) {
      throw new Error("The catalog files could not be loaded.");
    }

    const index = await indexResponse.json();
    state.documents = index.documents ?? [];
    state.categories = await categoriesResponse.json();
    state.categoriesById = new Map(state.categories.map((category) => [category.id, category]));
    els.status.hidden = true;
    render();
  } catch (error) {
    els.status.hidden = false;
    els.status.textContent = error instanceof Error ? error.message : "The catalog could not be loaded.";
  }
}

els.search.addEventListener("input", () => {
  state.query = els.search.value;
  render();
});

els.sort.addEventListener("change", () => {
  state.sort = els.sort.value === "recent" ? "recent" : "name";
  render();
});

els.hideArchived.addEventListener("change", () => {
  state.hideArchived = els.hideArchived.checked;
  render();
});

els.hideDead.addEventListener("change", () => {
  state.hideDead = els.hideDead.checked;
  render();
});

els.filterToggle?.addEventListener("click", () => {
  const open = els.filters.classList.toggle("is-open");
  els.filterToggle.setAttribute("aria-expanded", String(open));
});

readStateFromUrl();
load();
