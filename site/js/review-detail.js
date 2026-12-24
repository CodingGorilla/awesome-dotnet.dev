import { apiFetch, getSignedInUser } from "./auth.js";
import { createCommercialTagFieldset, otherTags, readCommercialTags } from "./commercial-tags.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const detailStatus = document.querySelector("#detail-status");
const detail = document.querySelector("#review-detail");

function addText(parent, text) {
  parent.appendChild(document.createTextNode(text ?? ""));
}

function addParagraph(parent, text, className) {
  const paragraph = document.createElement("p");
  if (className) {
    paragraph.className = className;
  }
  addText(paragraph, text);
  parent.appendChild(paragraph);
  return paragraph;
}

function addHeading(parent, text) {
  const heading = document.createElement("h2");
  addText(heading, text);
  parent.appendChild(heading);
}

function addPre(parent, text) {
  const pre = document.createElement("pre");
  pre.className = "plain-excerpt";
  addText(pre, text || "(none)");
  parent.appendChild(pre);
}

function submissionId() {
  return new URLSearchParams(window.location.search).get("id") || "";
}

function renderDetail(payload) {
  const submission = payload.submission;
  detail.replaceChildren();

  const article = document.createElement("article");
  article.className = "submission-card";
  if (payload.isAppeal) {
    article.classList.add("is-appeal");
  }

  const heading = document.createElement("h2");
  addText(heading, submission.proposedTitle || submission.id);
  article.appendChild(heading);

  addParagraph(article, `State: ${submission.state}`, "meta");
  addParagraph(article, `Submitter: ${submission.submitterLogin}`, "meta");
  if (payload.isAppeal) {
    addParagraph(article, "This submission is an appeal.", "badge badge-appeal");
  }
  if (submission.state === "accepted") {
    addParagraph(
      article,
      submission.catalogPublishStatus === "published"
        ? "Auto-accepted and already published. A reviewer can still look at it."
        : "Auto-accepted. It stays unpublished until the batch publish workflow runs, unless a reviewer rejects it first."
    );
  }

  addHeading(article, "Submitter fields");
  addParagraph(article, `Title: ${submission.proposedTitle || ""}`);
  addParagraph(article, `Project URL: ${submission.projectUrl || "(none)"}`);
  addParagraph(article, `NuGet URL: ${submission.nugetUrl || "(none)"}`);
  addParagraph(article, `Category: ${submission.proposedCategoryId || ""}`);
  addParagraph(article, `Tags: ${(submission.tags ?? []).join(", ") || "(none)"}`);
  addParagraph(article, "Description:");
  addPre(article, submission.proposedDescription);
  addParagraph(article, "Rationale:");
  addPre(article, submission.rationale);

  if (submission.appeal?.text) {
    addHeading(article, "Appeal");
    addParagraph(article, `Submitted ${submission.appeal.submittedAt} by ${submission.appeal.submitterLogin}`, "meta");
    addPre(article, submission.appeal.text);
  }

  addHeading(article, "Deterministic checks");
  if (submission.checks?.length) {
    const checks = document.createElement("ul");
    for (const check of submission.checks) {
      const item = document.createElement("li");
      addText(item, `${check.id} (${check.target}): ${check.outcome}. ${check.reason}`);
      checks.appendChild(item);
    }
    article.appendChild(checks);
  } else {
    addParagraph(article, "No checks recorded.");
  }

  addHeading(article, "Stability");
  if (submission.reviewFacts) {
    addParagraph(article, `Score: ${submission.reviewFacts.stabilityScore}`);
    const notes = document.createElement("ul");
    for (const note of submission.reviewFacts.stabilityNotes ?? []) {
      const item = document.createElement("li");
      addText(item, note);
      notes.appendChild(item);
    }
    article.appendChild(notes);
    addParagraph(article, `Maintenance: ${submission.reviewFacts.maintenanceStatus || "unknown"}`);
    addParagraph(article, `Latest version: ${submission.reviewFacts.latestVersion || "unknown"}`);
    addParagraph(article, `Open issues: ${submission.reviewFacts.openIssues ?? "unknown"}`);
    addParagraph(
      article,
      submission.reviewFacts.testsFound
        ? `Tests found: yes${submission.reviewFacts.testsFoundSource ? ` (${submission.reviewFacts.testsFoundSource})` : ""}`
        : "Tests found: no"
    );
    addParagraph(article, `Coverage: ${submission.reviewFacts.coveragePercent ?? "not found"}`);
    if (submission.reviewFacts.coverageReportingNote) {
      addParagraph(article, submission.reviewFacts.coverageReportingNote);
    }
  } else {
    addParagraph(article, "Stability facts are not available yet.");
  }

  addHeading(article, "AI opinions");
  if (submission.aiReview) {
    addParagraph(article, `Status: ${submission.aiReview.status}`);
    if (submission.aiReview.generallyUseful) {
      addParagraph(article, `Generally useful: ${submission.aiReview.generallyUseful.opinion}. ${submission.aiReview.generallyUseful.reason}`);
    }
    if (submission.aiReview.documentationQuality) {
      addParagraph(article, `Documentation: ${submission.aiReview.documentationQuality.opinion}. ${submission.aiReview.documentationQuality.reason}`);
    }
    if (submission.aiReview.overallRecommendation) {
      addParagraph(article, `Overall: ${submission.aiReview.overallRecommendation}. ${submission.aiReview.overallReason || ""}`);
    }
    if (submission.aiReview.incompleteReason) {
      addParagraph(article, submission.aiReview.incompleteReason);
    }
  } else {
    addParagraph(article, "No AI review is stored.");
  }

  if (submission.routing?.reason) {
    addParagraph(article, `Routing: ${submission.routing.reason}`);
  }

  addHeading(article, "Injection flags");
  if (submission.injectionFlags?.length) {
    const flags = document.createElement("ul");
    for (const flag of submission.injectionFlags) {
      const item = document.createElement("li");
      addText(item, flag);
      flags.appendChild(item);
    }
    article.appendChild(flags);
  } else {
    addParagraph(article, "None.");
  }

  addHeading(article, "README excerpt");
  addPre(article, submission.reviewFacts?.readmeExcerpt);

  addHeading(article, "Audit trail");
  if (payload.audit?.length) {
    const audit = document.createElement("ul");
    for (const entry of payload.audit) {
      const item = document.createElement("li");
      addText(item, `${entry.when} · ${entry.who} · ${entry.fromState || "(none)"} → ${entry.toState}. ${entry.reason}`);
      audit.appendChild(item);
    }
    article.appendChild(audit);
  } else {
    addParagraph(article, "No audit records yet.");
  }

  const waiting = ["pending", "rejected_auto", "accepted", "appealed"].includes(submission.state);
  const canEditTags = waiting && submission.catalogPublishStatus !== "published";
  if (waiting) {
    const form = document.createElement("form");
    form.className = "stack-form";
    const tagFieldset = createCommercialTagFieldset(submission.tags ?? [], { disabled: !canEditTags });
    form.appendChild(tagFieldset);
    const remaining = otherTags(submission.tags);
    if (remaining.length) {
      addParagraph(form, `Other existing tags kept as-is: ${remaining.join(", ")}`, "hint");
    }
    const reasonLabel = document.createElement("label");
    addText(reasonLabel, "Rejection reason");
    const reason = document.createElement("textarea");
    reason.maxLength = 1000;
    reason.rows = 4;
    reasonLabel.appendChild(reason);
    form.appendChild(reasonLabel);

    const actions = document.createElement("div");
    actions.className = "form-actions";
    const saveTags = document.createElement("button");
    saveTags.type = "button";
    saveTags.textContent = "Save tags";
    saveTags.hidden = !canEditTags;
    const approve = document.createElement("button");
    approve.type = "button";
    approve.textContent = "Approve";
    const reject = document.createElement("button");
    reject.type = "button";
    reject.textContent = "Reject";
    actions.append(saveTags, approve, reject);
    form.appendChild(actions);
    article.appendChild(form);

    const result = document.createElement("p");
    result.className = "meta";
    article.appendChild(result);

    saveTags.addEventListener("click", async () => {
      saveTags.disabled = true;
      approve.disabled = true;
      reject.disabled = true;
      const response = await apiFetch(`/api/review/submissions/${submission.id}/tags`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ tags: readCommercialTags(tagFieldset) })
      });
      const body = await response.json().catch(() => ({}));
      if (response.ok) {
        result.textContent = "Commercial tags were saved.";
        submission.tags = body.submission?.tags ?? readCommercialTags(tagFieldset);
      } else {
        result.textContent = body.error || "Could not save the commercial tags.";
      }
      saveTags.disabled = false;
      approve.disabled = false;
      reject.disabled = false;
    });

    approve.addEventListener("click", async () => {
      approve.disabled = true;
      reject.disabled = true;
      saveTags.disabled = true;
      const response = await apiFetch(`/api/review/submissions/${submission.id}/approve`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ tags: readCommercialTags(tagFieldset) })
      });
      if (response.ok) {
        window.location.href = "/review/";
        return;
      }
      const body = await response.json().catch(() => ({}));
      result.textContent = body.error || "Could not approve the submission.";
      approve.disabled = false;
      reject.disabled = false;
      saveTags.disabled = false;
    });

    reject.addEventListener("click", async () => {
      if (!reason.value.trim()) {
        result.textContent = "A rejection reason is required.";
        return;
      }
      approve.disabled = true;
      reject.disabled = true;
      saveTags.disabled = true;
      const response = await apiFetch(`/api/review/submissions/${submission.id}/reject`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ reason: reason.value.trim() })
      });
      if (response.ok) {
        window.location.href = "/review/";
        return;
      }
      const body = await response.json().catch(() => ({}));
      result.textContent = body.error || "Could not reject the submission.";
      approve.disabled = false;
      reject.disabled = false;
      saveTags.disabled = false;
    });
  }

  detail.appendChild(article);
}

async function init() {
  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (!user && !localLogin) {
    authStatus.textContent = "Sign in with GitHub to review submissions.";
    signIn.hidden = false;
    detailStatus.textContent = "";
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;

  const id = submissionId();
  if (!id) {
    detailStatus.textContent = "A submission id is required.";
    return;
  }

  const response = await apiFetch(`/api/review/submissions/${encodeURIComponent(id)}`);
  if (response.status === 401) {
    detailStatus.textContent = "Sign in with GitHub to review submissions.";
    signIn.hidden = false;
    return;
  }
  if (response.status === 403) {
    detailStatus.textContent = "Reviewer access is required.";
    return;
  }
  if (!response.ok) {
    detailStatus.textContent = "Could not load the submission.";
    return;
  }

  detailStatus.textContent = "";
  renderDetail(await response.json());
}

init().catch((error) => {
  detailStatus.textContent = error.message;
});
