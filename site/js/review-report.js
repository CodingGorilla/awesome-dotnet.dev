import { apiFetch, getSignedInUser } from "./auth.js";

const authStatus = document.querySelector("#auth-status");
const signIn = document.querySelector("#sign-in");
const detailStatus = document.querySelector("#detail-status");
const detail = document.querySelector("#report-detail");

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

function reportId() {
  return new URLSearchParams(window.location.search).get("id") || "";
}

function renderDetail(payload) {
  const report = payload.report;
  detail.replaceChildren();

  const article = document.createElement("article");
  article.className = "submission-card";

  const heading = document.createElement("h2");
  addText(heading, report.projectName || report.projectId);
  article.appendChild(heading);

  addParagraph(article, `Project id: ${report.projectId}`, "meta");
  addParagraph(article, `Reporter: ${report.reporterLogin}`, "meta");
  addParagraph(article, `Reason: ${report.reason}`, "meta");
  addParagraph(article, `State: ${report.state}`, "meta");
  addParagraph(article, `Submitted: ${report.createdAt}`, "meta");
  if (report.projectUrl) {
    addParagraph(article, `Listed URL: ${report.projectUrl}`);
  }

  const noteHeading = document.createElement("h3");
  addText(noteHeading, "Note");
  article.appendChild(noteHeading);
  const note = document.createElement("pre");
  note.className = "plain-excerpt";
  addText(note, report.note || "(none)");
  article.appendChild(note);

  if (payload.project) {
    const edit = document.createElement("p");
    const link = document.createElement("a");
    link.href = `/review/edit/?id=${encodeURIComponent(report.projectId)}&reportId=${encodeURIComponent(report.id)}`;
    addText(link, "Edit this catalog entry");
    edit.appendChild(link);
    article.appendChild(edit);
  }

  if (report.state === "open") {
    const dismiss = document.createElement("button");
    dismiss.type = "button";
    dismiss.textContent = "Dismiss report";
    article.appendChild(dismiss);
    const result = document.createElement("p");
    result.className = "meta";
    article.appendChild(result);

    dismiss.addEventListener("click", async () => {
      dismiss.disabled = true;
      const response = await apiFetch(`/api/review/reports/${encodeURIComponent(report.id)}/dismiss`, {
        method: "POST"
      });
      if (response.ok) {
        window.location.href = "/review/";
        return;
      }
      const body = await response.json().catch(() => ({}));
      result.textContent = body.error || "Could not dismiss the report.";
      dismiss.disabled = false;
    });
  }

  detail.appendChild(article);
}

async function init() {
  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (!user && !localLogin) {
    authStatus.textContent = "Sign in with GitHub to review reports.";
    signIn.hidden = false;
    detailStatus.textContent = "";
    return;
  }

  authStatus.textContent = user
    ? `Signed in as ${user.login}.`
    : `Local development login: ${localLogin}.`;

  const id = reportId();
  if (!id) {
    detailStatus.textContent = "A report id is required.";
    return;
  }

  const response = await apiFetch(`/api/review/reports/${encodeURIComponent(id)}`);
  if (response.status === 401) {
    detailStatus.textContent = "Sign in with GitHub to review reports.";
    signIn.hidden = false;
    return;
  }
  if (response.status === 403) {
    detailStatus.textContent = "Reviewer access is required.";
    return;
  }
  if (!response.ok) {
    detailStatus.textContent = "Could not load the report.";
    return;
  }

  detailStatus.textContent = "";
  renderDetail(await response.json());
}

init().catch((error) => {
  detailStatus.textContent = error.message;
});
