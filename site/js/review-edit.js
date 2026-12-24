import { apiFetch, getSignedInUser } from "./auth.js";
import { CATALOG_TAGS, canonicalizeTag } from "./catalog-tags.js";
import { filterChipSelector, readChipSelector, renderChipSelector } from "./chip-select.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const editStatus = document.querySelector("#edit-status");
const form = document.querySelector("#edit-form");
const categoryList = document.querySelector("#category-list");
const categoryFilter = document.querySelector("#category-filter");
const selectedCategories = document.querySelector("#selected-categories");
const tagList = document.querySelector("#commercial-tags");
const markDelete = document.querySelector("#mark-delete");
const result = document.querySelector("#form-result");
const auditTrail = document.querySelector("#audit-trail");
const saveButton = document.querySelector("#save-button");

function addText(parent, text) {
  parent.appendChild(document.createTextNode(text ?? ""));
}

function projectId() {
  return new URLSearchParams(window.location.search).get("id") || "";
}

function reportId() {
  return new URLSearchParams(window.location.search).get("reportId") || "";
}

function showResult(message, reasons = []) {
  result.hidden = false;
  result.replaceChildren();
  const paragraph = document.createElement("p");
  paragraph.textContent = message;
  result.appendChild(paragraph);
  if (reasons.length) {
    const list = document.createElement("ul");
    for (const reason of reasons) {
      const item = document.createElement("li");
      item.textContent = reason;
      list.appendChild(item);
    }
    result.appendChild(list);
  }
}

let categoryNames = new Map();

function renderCategories(categories, selected) {
  categoryNames = new Map(categories.map((category) => [category.id, category.name]));
  renderChipSelector(
    categoryList,
    categories.map((category) => ({
      value: category.id,
      label: category.name,
      nested: Boolean(category.parentId)
    })),
    selected ?? []
  );
  categoryList.classList.add("is-scrollable");
  applyCategoryFilter();
}

function applyCategoryFilter() {
  filterChipSelector(categoryList, categoryFilter.value);
  const selected = readChipSelector(categoryList).map((id) => categoryNames.get(id) || id);
  selectedCategories.textContent = selected.length
    ? `Selected: ${selected.join(", ")}`
    : "Selected: none";
}

function pendingEditStatus(pendingEdit) {
  if (pendingEdit?.delete) {
    return "A pending deletion is stored. Saving without the deletion mark undoes it. Other field changes stay pending until publish.";
  }
  if (pendingEdit) {
    return "A pending edit is already stored. Saving updates that pending edit.";
  }
  return "";
}

function renderTags(selected) {
  const canonical = [...new Set((selected ?? []).map(canonicalizeTag))];
  renderChipSelector(tagList, CATALOG_TAGS, canonical);
}

function renderAudit(pendingEdit) {
  auditTrail.replaceChildren();
  if (!pendingEdit?.audit?.length) {
    return;
  }

  const heading = document.createElement("h2");
  addText(heading, "Pending edit audit");
  auditTrail.appendChild(heading);
  const list = document.createElement("ul");
  for (const entry of pendingEdit.audit) {
    const item = document.createElement("li");
    const changes = (entry.changes ?? [])
      .map((change) => `${change.field}: ${change.from || "(none)"} → ${change.to || "(none)"}`)
      .join("; ");
    addText(item, `${entry.when} · ${entry.who}. ${entry.reason}${changes ? ` ${changes}` : ""}`);
    list.appendChild(item);
  }
  auditTrail.appendChild(list);
}

async function init() {
  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (!user && !localLogin) {
    authStatus.textContent = "Sign in with GitHub to edit catalog entries.";
    signIn.hidden = false;
    editStatus.textContent = "";
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;

  const id = projectId();
  if (!id) {
    editStatus.textContent = "A project id is required.";
    return;
  }

  const [entryResponse, categoriesResponse] = await Promise.all([
    apiFetch(`/api/review/catalog/${encodeURIComponent(id)}`),
    fetch("/data/categories.json")
  ]);

  if (entryResponse.status === 401) {
    editStatus.textContent = "Sign in with GitHub to edit catalog entries.";
    signIn.hidden = false;
    return;
  }
  if (entryResponse.status === 403) {
    editStatus.textContent = "Reviewer access is required.";
    return;
  }
  if (!entryResponse.ok || !categoriesResponse.ok) {
    editStatus.textContent = "Could not load the catalog entry.";
    return;
  }

  const entry = await entryResponse.json();
  const categories = await categoriesResponse.json();
  document.querySelector("#name").value = entry.name || "";
  document.querySelector("#description").value = entry.description || "";
  document.querySelector("#url").value = entry.url || "";
  document.querySelector("#listing-status").value = entry.listingStatus || "listed";
  markDelete.checked = Boolean(entry.delete || entry.pendingEdit?.delete);
  renderCategories(categories, entry.categoryIds);
  renderTags(entry.tags ?? []);
  renderAudit(entry.pendingEdit);
  editStatus.textContent = pendingEditStatus(entry.pendingEdit);
  form.hidden = false;
}

form.addEventListener("submit", async (event) => {
  event.preventDefault();
  const categoryIds = readChipSelector(categoryList);
  if (!categoryIds.length) {
    showResult("Choose at least one category from the existing catalog.");
    return;
  }

  saveButton.disabled = true;
  const response = await apiFetch(`/api/review/catalog/${encodeURIComponent(projectId())}`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      name: document.querySelector("#name").value.trim(),
      description: document.querySelector("#description").value.trim(),
      url: document.querySelector("#url").value.trim(),
      listingStatus: document.querySelector("#listing-status").value,
      categoryIds,
      tags: readChipSelector(tagList),
      delete: markDelete.checked,
      reportId: reportId() || null
    })
  });
  const body = await response.json().catch(() => ({}));
  if (response.ok) {
    if (reportId()) {
      window.location.href = "/review/";
      return;
    }

    showResult(markDelete.checked
      ? "The pending deletion was saved. The weekly publish job will remove this entry from the catalog."
      : "The pending edit was saved. The weekly publish job will apply it to the catalog.");
    renderAudit(body.pendingEdit);
    editStatus.textContent = pendingEditStatus(body.pendingEdit);
    saveButton.disabled = false;
    return;
  }

  showResult(body.error || "Could not save the catalog edit.", body.reasons ?? []);
  saveButton.disabled = false;
});

categoryFilter.addEventListener("input", applyCategoryFilter);
categoryFilter.addEventListener("keydown", (event) => {
  if (event.key === "Enter") {
    event.preventDefault();
  }
});
categoryList.addEventListener("click", () => {
  applyCategoryFilter();
});

init().catch((error) => {
  editStatus.textContent = error.message;
});
