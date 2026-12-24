import { apiFetch, getSignedInUser } from "./auth.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const listStatus = document.querySelector("#list-status");
const list = document.querySelector("#review-list");
const reportStatus = document.querySelector("#report-status");
const reportList = document.querySelector("#report-list");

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

function renderReport(item) {
  const article = document.createElement("article");
  article.className = "submission-card";

  const heading = document.createElement("h2");
  const link = document.createElement("a");
  link.href = `/review/report/?id=${encodeURIComponent(item.id)}`;
  addText(link, item.projectName || item.projectId);
  heading.appendChild(link);
  article.appendChild(heading);

  const reason = document.createElement("p");
  addText(reason, item.reasonLabel || item.reason);
  article.appendChild(reason);

  const meta = document.createElement("p");
  meta.className = "meta";
  addText(meta, `${item.reporterLogin} · ${item.createdAt}`);
  article.appendChild(meta);

  if (item.note) {
    const note = document.createElement("pre");
    note.className = "plain-excerpt";
    addText(note, item.note);
    article.appendChild(note);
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
    reportStatus.textContent = "";
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;

  const [submissionResponse, reportResponse] = await Promise.all([
    apiFetch("/api/review/submissions"),
    apiFetch("/api/review/reports")
  ]);

  if (submissionResponse.status === 401 || reportResponse.status === 401) {
    listStatus.textContent = "Sign in with GitHub to review submissions.";
    reportStatus.textContent = "";
    signIn.hidden = false;
    return;
  }

  if (submissionResponse.status === 403 || reportResponse.status === 403) {
    listStatus.textContent = "Reviewer access is required.";
    reportStatus.textContent = "";
    return;
  }

  if (!submissionResponse.ok) {
    listStatus.textContent = "Could not load the review queue.";
  } else {
    const items = await submissionResponse.json();
    list.replaceChildren();
    if (!items.length) {
      listStatus.textContent = "Nothing is waiting on a reviewer.";
    } else {
      listStatus.textContent = `${items.length} submission${items.length === 1 ? "" : "s"} waiting.`;
      for (const item of items) {
        list.appendChild(renderItem(item));
      }
    }
  }

  if (!reportResponse.ok) {
    reportStatus.textContent = "Could not load problem reports.";
    return;
  }

  const reports = await reportResponse.json();
  reportList.replaceChildren();
  if (!reports.length) {
    reportStatus.textContent = "No open problem reports.";
    return;
  }

  reportStatus.textContent = `${reports.length} open report${reports.length === 1 ? "" : "s"}.`;
  for (const item of reports) {
    reportList.appendChild(renderReport(item));
  }
}

document.querySelector("#edit-lookup")?.addEventListener("submit", (event) => {
  event.preventDefault();
  const id = document.querySelector("#edit-project-id").value.trim();
  if (id) {
    window.location.href = `/review/edit/?id=${encodeURIComponent(id)}`;
  }
});

init().catch((error) => {
  listStatus.textContent = error.message;
});
