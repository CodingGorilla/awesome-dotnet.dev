import { apiFetch, getSignedInUser } from "./auth.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const projectStatus = document.querySelector("#project-status");
const projectSummary = document.querySelector("#project-summary");
const form = document.querySelector("#report-form");
const note = document.querySelector("#note");
const result = document.querySelector("#form-result");
const reportButton = document.querySelector("#report-button");

function projectId() {
  return new URLSearchParams(window.location.search).get("id") || "";
}

function addText(parent, text) {
  parent.appendChild(document.createTextNode(text ?? ""));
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

async function loadProject(id) {
  const response = await fetch("/data/search-index.json");
  if (!response.ok) {
    throw new Error("The catalog could not be loaded.");
  }

  const index = await response.json();
  return (index.documents ?? []).find((doc) => doc.id === id) ?? null;
}

async function init() {
  const id = projectId();
  const redirect = id ? `/report/?id=${encodeURIComponent(id)}` : "/report/";
  signIn.href = `/.auth/login/github?post_login_redirect_uri=${encodeURIComponent(redirect)}`;

  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (!user && !localLogin) {
    authStatus.textContent = "Sign in with GitHub to report a problem.";
    signIn.hidden = false;
    projectStatus.textContent = "";
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;

  if (!id) {
    projectStatus.textContent = "A project id is required.";
    return;
  }

  const project = await loadProject(id);
  if (!project) {
    projectStatus.textContent = "That catalog project was not found.";
    return;
  }

  projectStatus.textContent = "";
  const heading = document.createElement("h2");
  addText(heading, project.name);
  projectSummary.appendChild(heading);
  const meta = document.createElement("p");
  meta.className = "meta";
  addText(meta, project.url || "");
  projectSummary.appendChild(meta);

  form.hidden = false;
}

note.addEventListener("input", () => {
  document.querySelector("#note-count").textContent = String(note.value.length);
});

form.addEventListener("submit", async (event) => {
  event.preventDefault();
  const reason = form.querySelector("input[name=reason]:checked")?.value;
  if (!reason) {
    showResult("Choose one report reason.");
    return;
  }

  reportButton.disabled = true;
  const response = await apiFetch("/api/reports", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      projectId: projectId(),
      reason,
      note: note.value.trim()
    })
  });
  const body = await response.json().catch(() => ({}));
  if (response.ok) {
    form.hidden = true;
    showResult("The report was saved. A reviewer will look at it. The catalog listing was not changed.");
    return;
  }

  showResult(body.error || "Could not save the report.", body.reasons ?? []);
  reportButton.disabled = false;
});

init().catch((error) => {
  projectStatus.textContent = error.message;
});
