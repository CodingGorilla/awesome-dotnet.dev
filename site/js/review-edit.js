import { apiFetch, getSignedInUser } from "./auth.js";
import { otherTags, readCommercialTags, renderCommercialTagCheckboxes } from "./commercial-tags.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const editStatus = document.querySelector("#edit-status");
const form = document.querySelector("#edit-form");
const categoryList = document.querySelector("#category-list");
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
  categoryList.replaceChildren();
  const selectedIds = new Set(selected ?? []);
  for (const category of categories) {
    const label = document.createElement("label");
    const input = document.createElement("input");
    input.type = "checkbox";
    input.name = "categoryIds";
    input.value = category.id;
    input.checked = selectedIds.has(category.id);
    label.appendChild(input);
    addText(label, category.parentId ? ` ${category.name}` : ` ${category.name}`);
    categoryList.appendChild(label);
  }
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
  renderCommercialTagCheckboxes(document.querySelector("#commercial-tags"), entry.tags ?? []);
  const remaining = otherTags(entry.tags);
  const otherTagsNote = document.querySelector("#other-tags");
  if (remaining.length) {
    otherTagsNote.hidden = false;
    otherTagsNote.textContent = `Other existing tags kept as-is: ${remaining.join(", ")}`;
  } else {
    otherTagsNote.hidden = true;
    otherTagsNote.textContent = "";
  }
  renderAudit(entry.pendingEdit);
  editStatus.textContent = entry.pendingEdit
    ? "A pending edit is already stored. Saving updates that pending edit."
    : "";
  form.hidden = false;
}

form.addEventListener("submit", async (event) => {
  event.preventDefault();
  const categoryIds = [...form.querySelectorAll("input[name=categoryIds]:checked")].map((input) => input.value);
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
      tags: readCommercialTags(document.querySelector("#commercial-tags"))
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
