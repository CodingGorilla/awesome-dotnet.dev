import { apiFetch, getSignedInUser } from "./auth.js";
import { CATALOG_TAGS, canonicalizeTag } from "./catalog-tags.js";
import { readChipSelector, renderChipSelector } from "./chip-select.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const editStatus = document.querySelector("#edit-status");
const form = document.querySelector("#edit-form");
const categoryList = document.querySelector("#category-list");
const tagList = document.querySelector("#commercial-tags");
const result = document.querySelector("#form-result");
const auditTrail = document.querySelector("#audit-trail");
const saveButton = document.querySelector("#save-button");

function addText(parent, text) {
  parent.appendChild(document.createTextNode(text ?? ""));
}

function projectId() {
  return new URLSearchParams(window.location.search).get("id") || "";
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

function renderCategories(categories, selected) {
  renderChipSelector(
    categoryList,
    categories.map((category) => ({
      value: category.id,
      label: category.name,
      nested: Boolean(category.parentId)
    })),
    selected ?? []
  );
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
  renderCategories(categories, entry.categoryIds);
  renderTags(entry.tags ?? []);
  renderAudit(entry.pendingEdit);
  editStatus.textContent = entry.pendingEdit
    ? "A pending edit is already stored. Saving updates that pending edit."
    : "";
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
      tags: readChipSelector(tagList)
    })
  });
  const body = await response.json().catch(() => ({}));
  if (response.ok) {
    showResult("The pending edit was saved. The weekly publish job will apply it to the catalog.");
    renderAudit(body.pendingEdit);
    saveButton.disabled = false;
    return;
  }

  showResult(body.error || "Could not save the catalog edit.", body.reasons ?? []);
  saveButton.disabled = false;
});

init().catch((error) => {
  editStatus.textContent = error.message;
});
