import { apiFetch, getSignedInUser } from "./auth.js";
import { CATALOG_TAGS } from "./catalog-tags.js";
import { readChipSelector, renderChipSelector } from "./chip-select.js";

const form = document.querySelector("#submit-form");
const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const categoryList = document.querySelector("#category-list");
const tagList = document.querySelector("#commercial-tags");
const title = document.querySelector("#title");
const description = document.querySelector("#description");
const rationale = document.querySelector("#rationale");
const result = document.querySelector("#form-result");
const submitButton = document.querySelector("#submit-button");
const submitStatus = document.querySelector("#submit-status");
const submitStatusText = document.querySelector("#submit-status-text");

let submitting = false;
let categories = [];

function setCount(field, target) {
  target.textContent = String(field.value.length);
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

function setBusy(busy, message = "") {
  submitting = busy;
  form.setAttribute("aria-busy", busy ? "true" : "false");
  submitButton.disabled = busy;
  submitButton.textContent = busy ? "Submitting…" : "Submit project";
  submitStatus.hidden = !busy;
  if (busy) {
    submitStatusText.textContent = message;
  }
}

function categoryItems() {
  return categories.map((item) => ({
    value: item.id,
    label: item.name,
    nested: Boolean(item.parentId)
  }));
}

function renderSelectors(selectedCategories = [], selectedTags = []) {
  renderChipSelector(categoryList, categoryItems(), selectedCategories);
  renderChipSelector(tagList, CATALOG_TAGS, selectedTags);
}

async function loadCategories() {
  const response = await fetch("/data/categories.json");
  categories = await response.json();
  renderSelectors();
}

async function init() {
  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (!user && !localLogin) {
    window.location.replace("/submit/");
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;
  form.hidden = false;
  await loadCategories();
}

description.addEventListener("input", () => setCount(description, document.querySelector("#description-count")));
rationale.addEventListener("input", () => setCount(rationale, document.querySelector("#rationale-count")));

form.addEventListener("submit", async (event) => {
  event.preventDefault();
  if (submitting) {
    return;
  }

  result.hidden = true;
  submitting = true;
  submitButton.disabled = true;

  const projectTitle = title.value.trim();
  if (!projectTitle) {
    showResult("A title or package name is required.");
    setBusy(false);
    return;
  }

  const projectUrl = document.querySelector("#project-url").value.trim();
  const nugetUrl = document.querySelector("#nuget-url").value.trim();
  if (!projectUrl && !nugetUrl) {
    showResult("Provide a project URL, a NuGet URL, or both.");
    setBusy(false);
    return;
  }

  const proposedCategoryIds = readChipSelector(categoryList);
  if (!proposedCategoryIds.length) {
    showResult("Choose at least one category from the existing catalog.");
    setBusy(false);
    return;
  }

  setBusy(true, "Saving submission and running automatic checks…");

  try {
    const response = await apiFetch("/api/submissions", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        title: projectTitle,
        projectUrl: projectUrl || null,
        nugetUrl: nugetUrl || null,
        proposedCategoryId: proposedCategoryIds[0],
        proposedCategoryIds,
        description: description.value,
        rationale: rationale.value,
        tags: readChipSelector(tagList)
      })
    });

    const payload = await response.json().catch(() => ({}));
    if (!response.ok) {
      showResult(payload.error ?? "The submission could not be stored.", payload.reasons ?? []);
      return;
    }

    if (payload.state === "rejected_auto") {
      showResult("The submission was rejected by automatic checks.", payload.rejectionReasons ?? []);
      return;
    }

    if (payload.state === "received") {
      showResult("The submission was stored. Automatic checks did not finish yet and can be retried from My submissions.");
      return;
    }

    if (payload.id) {
      setBusy(true, "Running review…");
      await apiFetch(`/api/submissions/${payload.id}/ai-review`, { method: "POST" }).catch(() => {});
    }

    showResult("The submission passed automatic checks and is pending review.");
    form.reset();
    renderSelectors();
    setCount(description, document.querySelector("#description-count"));
    setCount(rationale, document.querySelector("#rationale-count"));
  } catch (error) {
    showResult(error?.message || "The submission could not be stored.");
  } finally {
    setBusy(false);
  }
});

init().catch((error) => {
  authStatus.textContent = error.message;
  signIn.hidden = false;
});
