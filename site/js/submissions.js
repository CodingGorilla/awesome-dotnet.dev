import { apiFetch, getSignedInUser } from "./auth.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const listStatus = document.querySelector("#list-status");
const list = document.querySelector("#submission-list");

function stateLabel(state) {
  if (state === "rejected_auto") return "Rejected by automatic checks";
  if (state === "pending") return "Pending review";
  if (state === "accepted") return "Accepted, still available for review";
  if (state === "received") return "Received, checks not finished";
  return state;
}

function renderSubmission(submission) {
  const article = document.createElement("article");
  article.className = "submission-card";

  const heading = document.createElement("h2");
  heading.textContent = submission.proposedTitle || submission.projectUrl || submission.nugetUrl || submission.id;
  article.appendChild(heading);

  const meta = document.createElement("p");
  meta.className = "meta";
  meta.textContent = `${stateLabel(submission.state)} · ${submission.createdAt}`;
  article.appendChild(meta);

  if (submission.projectUrl) {
    const project = document.createElement("p");
    project.textContent = `Project: ${submission.projectUrl}`;
    article.appendChild(project);
  }

  if (submission.nugetUrl) {
    const nuget = document.createElement("p");
    nuget.textContent = `NuGet: ${submission.nugetUrl}`;
    article.appendChild(nuget);
  }

  const description = document.createElement("p");
  description.textContent = submission.proposedDescription;
  article.appendChild(description);

  if (submission.state === "rejected_auto" && submission.rejectionReasons?.length) {
    const reasons = document.createElement("ul");
    for (const reason of submission.rejectionReasons) {
      const item = document.createElement("li");
      item.textContent = reason;
      reasons.appendChild(item);
    }
    article.appendChild(reasons);
  }

  if (submission.checks?.length) {
    const checks = document.createElement("ul");
    for (const check of submission.checks) {
      const item = document.createElement("li");
      item.textContent = `${check.outcome}: ${check.reason}`;
      checks.appendChild(item);
    }
    article.appendChild(checks);
  }

  if (submission.state === "received") {
    if (submission.checksIncompleteReason) {
      const note = document.createElement("p");
      note.className = "meta";
      note.textContent = submission.checksIncompleteReason;
      article.appendChild(note);
    }

    const retry = document.createElement("button");
    retry.type = "button";
    retry.textContent = "Retry checks";
    retry.addEventListener("click", async () => {
      retry.disabled = true;
      const response = await apiFetch(`/api/submissions/${submission.id}/checks`, { method: "POST" });
      if (response.ok) {
        const checked = await response.json().catch(() => ({}));
        if (checked.state === "pending" && checked.id) {
          await apiFetch(`/api/submissions/${checked.id}/ai-review`, { method: "POST" }).catch(() => {});
        }
        await loadList();
      } else {
        retry.disabled = false;
      }
    });
    article.appendChild(retry);
  }

  if (submission.state === "pending" && submission.aiReviewPending) {
    const retryReview = document.createElement("button");
    retryReview.type = "button";
    retryReview.textContent = "Continue review";
    retryReview.addEventListener("click", async () => {
      retryReview.disabled = true;
      const response = await apiFetch(`/api/submissions/${submission.id}/ai-review`, { method: "POST" });
      if (response.ok) {
        await loadList();
      } else {
        retryReview.disabled = false;
      }
    });
    article.appendChild(retryReview);
  }

  return article;
}

async function loadList() {
  const response = await apiFetch("/api/submissions");
  if (response.status === 401) {
    listStatus.textContent = "Sign in with GitHub to see your submissions.";
    signIn.hidden = false;
    return;
  }

  if (!response.ok) {
    listStatus.textContent = "Could not load submissions.";
    return;
  }

  const submissions = await response.json();
  list.replaceChildren();
  if (!submissions.length) {
    listStatus.textContent = "You have not submitted any projects yet.";
    return;
  }

  listStatus.textContent = `${submissions.length} submission${submissions.length === 1 ? "" : "s"}.`;
  for (const submission of submissions) {
    list.appendChild(renderSubmission(submission));
  }
}

async function init() {
  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (!user && !localLogin) {
    authStatus.textContent = "Sign in with GitHub to see your submissions.";
    signIn.hidden = false;
    listStatus.textContent = "";
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;
  await loadList();
}

init().catch((error) => {
  listStatus.textContent = error.message;
});
