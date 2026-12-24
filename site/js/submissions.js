import { apiFetch, getSignedInUser } from "./auth.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const listStatus = document.querySelector("#list-status");
const list = document.querySelector("#submission-list");

const busyIds = new Set();

function stateLabel(submission) {
  const state = submission.state;
  if (state === "rejected_auto") return "Rejected by automatic checks";
  if (state === "rejected") return "Rejected by a reviewer";
  if (state === "pending") return "Pending review";
  if (state === "accepted") {
    return submission.catalogPublishStatus === "published"
      ? "Accepted and published"
      : "Accepted, waiting for the next catalog publish";
  }
  if (state === "approved") {
    return submission.catalogPublishStatus === "published"
      ? "Approved and published"
      : "Approved, waiting for the next catalog publish";
  }
  if (state === "appealed") return "Appeal waiting for a reviewer";
  if (state === "received") return "Received, checks not finished";
  return state;
}

function createBusyStatus(message) {
  const status = document.createElement("p");
  status.className = "busy-status";
  status.setAttribute("role", "status");
  status.setAttribute("aria-live", "polite");
  const spinner = document.createElement("span");
  spinner.className = "spinner";
  spinner.setAttribute("aria-hidden", "true");
  const text = document.createElement("span");
  text.className = "busy-status-text";
  text.textContent = message;
  status.append(spinner, text);
  return status;
}

function setCardBusy(article, button, busy, message = "") {
  article.setAttribute("aria-busy", busy ? "true" : "false");
  button.disabled = busy;
  const existing = article.querySelector(".busy-status");
  if (!busy) {
    existing?.remove();
    return;
  }

  if (existing) {
    const text = existing.querySelector(".busy-status-text");
    if (text) {
      text.textContent = message;
    }
    return;
  }

  article.appendChild(createBusyStatus(message));
}

function renderSubmission(submission) {
  const article = document.createElement("article");
  article.className = "submission-card";

  const heading = document.createElement("h2");
  heading.textContent = submission.proposedTitle || submission.projectUrl || submission.nugetUrl || submission.id;
  article.appendChild(heading);

  const meta = document.createElement("p");
  meta.className = "meta";
  meta.textContent = `${stateLabel(submission)} · ${submission.createdAt}`;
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

  if ((submission.state === "rejected_auto" || submission.state === "rejected") && submission.rejectionReasons?.length) {
    const reasons = document.createElement("ul");
    for (const reason of submission.rejectionReasons) {
      const item = document.createElement("li");
      item.textContent = reason;
      reasons.appendChild(item);
    }
    article.appendChild(reasons);
  }

  if (submission.state === "rejected" && submission.reviewerRejectionReason) {
    const reason = document.createElement("p");
    reason.textContent = `Reviewer reason: ${submission.reviewerRejectionReason}`;
    article.appendChild(reason);
  }

  if (submission.appeal?.text) {
    const appeal = document.createElement("p");
    appeal.textContent = `Appeal: ${submission.appeal.text}`;
    article.appendChild(appeal);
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
      if (busyIds.has(submission.id)) {
        return;
      }

      busyIds.add(submission.id);
      setCardBusy(article, retry, true, "Running checks…");
      retry.textContent = "Retrying…";
      try {
        const response = await apiFetch(`/api/submissions/${submission.id}/checks`, { method: "POST" });
        if (response.ok) {
          const checked = await response.json().catch(() => ({}));
          if (checked.state === "pending" && checked.id) {
            setCardBusy(article, retry, true, "Running review…");
            await apiFetch(`/api/submissions/${checked.id}/ai-review`, { method: "POST" }).catch(() => {});
          }
          await loadList();
        }
      } catch {
        // Restore the action so the user can retry.
      } finally {
        busyIds.delete(submission.id);
        if (article.isConnected) {
          retry.textContent = "Retry checks";
          setCardBusy(article, retry, false);
        }
      }
    });
    article.appendChild(retry);
  }

  if (submission.state === "pending" && submission.aiReviewPending) {
    const retryReview = document.createElement("button");
    retryReview.type = "button";
    retryReview.textContent = "Continue review";
    retryReview.addEventListener("click", async () => {
      if (busyIds.has(submission.id)) {
        return;
      }

      busyIds.add(submission.id);
      setCardBusy(article, retryReview, true, "Running review…");
      retryReview.textContent = "Reviewing…";
      try {
        const response = await apiFetch(`/api/submissions/${submission.id}/ai-review`, { method: "POST" });
        if (response.ok) {
          await loadList();
        }
      } catch {
        // Restore the action so the user can retry.
      } finally {
        busyIds.delete(submission.id);
        if (article.isConnected) {
          retryReview.textContent = "Continue review";
          setCardBusy(article, retryReview, false);
        }
      }
    });
    article.appendChild(retryReview);
  }

  if (submission.canAppeal) {
    const form = document.createElement("form");
    form.className = "stack-form";
    const label = document.createElement("label");
    label.textContent = "Appeal this rejection";
    const text = document.createElement("textarea");
    text.maxLength = 500;
    text.rows = 4;
    text.required = true;
    label.appendChild(text);
    form.appendChild(label);
    const hint = document.createElement("p");
    hint.className = "hint";
    hint.textContent = "One appeal is allowed. 500 characters maximum.";
    form.appendChild(hint);
    const appealButton = document.createElement("button");
    appealButton.type = "submit";
    appealButton.textContent = "Submit appeal";
    form.appendChild(appealButton);
    form.addEventListener("submit", async (event) => {
      event.preventDefault();
      if (busyIds.has(submission.id)) {
        return;
      }

      busyIds.add(submission.id);
      setCardBusy(article, appealButton, true, "Submitting appeal…");
      try {
        const response = await apiFetch(`/api/submissions/${submission.id}/appeal`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ text: text.value.trim() })
        });
        if (response.ok) {
          await loadList();
          return;
        }
        const body = await response.json().catch(() => ({}));
        hint.textContent = body.error || "Could not submit the appeal.";
      } catch {
        hint.textContent = "Could not submit the appeal.";
      } finally {
        busyIds.delete(submission.id);
        if (article.isConnected) {
          setCardBusy(article, appealButton, false);
        }
      }
    });
    article.appendChild(form);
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
