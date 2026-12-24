import { apiFetch, getSignedInUser } from "./auth.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const listStatus = document.querySelector("#list-status");
const list = document.querySelector("#review-list");

function addText(parent, text) {
  parent.appendChild(document.createTextNode(text ?? ""));
}

function renderItem(item) {
  const article = document.createElement("article");
  article.className = "submission-card";
  if (item.isAppeal) {
    article.classList.add("is-appeal");
  }

  const heading = document.createElement("h2");
  const link = document.createElement("a");
  link.href = `/review/detail/?id=${encodeURIComponent(item.id)}`;
  addText(link, item.proposedTitle || item.projectUrl || item.nugetUrl || item.id);
  heading.appendChild(link);
  article.appendChild(heading);

  const badges = document.createElement("p");
  badges.className = "review-badges";
  for (const reason of item.queueReasons ?? []) {
    const badge = document.createElement("span");
    badge.className = item.isAppeal && reason === "Appeal" ? "badge badge-appeal" : "badge";
    addText(badge, reason);
    badges.appendChild(badge);
  }
  article.appendChild(badges);

  const meta = document.createElement("p");
  meta.className = "meta";
  addText(meta, `${item.submitterLogin} · ${item.state} · ${item.createdAt}`);
  article.appendChild(meta);

  if (item.projectUrl) {
    const project = document.createElement("p");
    addText(project, `Project: ${item.projectUrl}`);
    article.appendChild(project);
  }

  if (item.nugetUrl) {
    const nuget = document.createElement("p");
    addText(nuget, `NuGet: ${item.nugetUrl}`);
    article.appendChild(nuget);
  }

  return article;
}

async function init() {
  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (!user && !localLogin) {
    authStatus.textContent = "Sign in with GitHub to review submissions.";
    signIn.hidden = false;
    listStatus.textContent = "";
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;

  const response = await apiFetch("/api/review/submissions");
  if (response.status === 401) {
    listStatus.textContent = "Sign in with GitHub to review submissions.";
    signIn.hidden = false;
    return;
  }

  if (response.status === 403) {
    listStatus.textContent = "Reviewer access is required.";
    return;
  }

  if (!response.ok) {
    listStatus.textContent = "Could not load the review queue.";
    return;
  }

  const items = await response.json();
  list.replaceChildren();
  if (!items.length) {
    listStatus.textContent = "Nothing is waiting on a reviewer.";
    return;
  }

  listStatus.textContent = `${items.length} submission${items.length === 1 ? "" : "s"} waiting.`;
  for (const item of items) {
    list.appendChild(renderItem(item));
  }
}

init().catch((error) => {
  listStatus.textContent = error.message;
});
