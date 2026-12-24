# Developer usage

This file is the developer documentation for the awesome-dotnet.dev repository. The public-facing project description lives in the root `README.md`.

Self-maintained, searchable catalog of .NET libraries, tools, and frameworks, published at https://awesome-dotnet.dev.

This repository contains:

- Committed JSON catalog files under `data/`. The original list was seeded once by a crawler that is now archived under `archive/`.
- A shared catalog library in `src/AwesomeDotnet.Core`. It holds the per-entry validation logic extracted from the archived crawler, plus catalog recheck, publish, and pending catalog-edit application. It works on existing catalog records. It does not download, parse, or import the original list.
- A thin `awesome-dotnet` CLI in `src/AwesomeDotnet.Cli`. Commands: `apply`, `mark-published`, and `recheck`.
- A static site that reads those committed JSON files, with client-side search and filters. The site builder in `src/AwesomeDotnet.SiteBuilder` reads the committed catalog and does not contact GitHub.
- A submissions API and form. Signed-in GitHub users can propose a new project or report a problem with a listed project. Deterministic checks run in the API after the submission is stored. Passing submissions get a separate AI review step. Shadow mode is on by default, so a person still decides. Reviewers use `/review/`. Approved and auto-accepted projects are published to the catalog in a weekly batch.

Based on [awesome-dotnet](https://github.com/quozd/awesome-dotnet) by Vitali Fokin and contributors, released under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). This project is not affiliated with or endorsed by the original maintainers. The catalog data in `data/` is also released under CC0.

## Requirements

- .NET 10 SDK
- A GitHub token in `GITHUB_TOKEN` (recommended). Authenticated GitHub API calls have a much higher rate limit. The submissions API still runs without a token, but GitHub may throttle it.
- Azure Functions Core Tools, if you want to run the submissions API locally.

## Archived crawler

The crawler that performed the one-time import of the initial catalog is archived. Its source is in `archive/src/AwesomeDotnet.Crawler`, its tests are in `archive/tests/AwesomeDotnet.Crawler.Tests`, and its former GitHub Actions workflow is in `archive/.github/workflows/crawler.yml`. That workflow is no longer under `.github/workflows`, so it cannot be started from the Actions tab.

The catalog JSON in `data/` is the committed result of that import, plus later approved submissions. Day-to-day work uses those files. New projects are added through the submissions flow and the weekly publish workflow.

The archived import used a maintenance window whose default cutoff was one year before the run. An entry is tagged `no-longer-maintained` only when it had **no commits and no issue or pull-request activity** since that cutoff. Otherwise it is `active`. If no usable activity date was found, the entry is tagged `unknown`.

## Data files

| File | Contents |
| --- | --- |
| `data/projects.json` | One record per imported project. Includes name, original URL, normalized repo (`github:owner/repo`, and the same idea for GitLab, Bitbucket, and SourceForge), description, category ids, license/commercial tags, source (`quozd-snapshot`), listing status, maintenance status (`active`, `no-longer-maintained`, `unknown`), and health evidence: last commit date, last issue/PR activity date, archived flag, signal used, signal date, and checked time. |
| `data/categories.json` | Categories and GUI subcategories, with ids, parent ids, and original order. Empty upstream categories are kept. |
| `data/crawler-runs.json` | One record per crawler run: timestamps, upstream commit, trigger, reference date, cutoff, and counts. |
| `data/status-history.json` | Status changes between runs (`maintenance`, listing `status`, and `repoArchived`). The first run writes no history rows, because there is no previous run to compare against. |
| `data/parse-report.json` | Parse recoveries, unparsed lines, exclusions, merged duplicate listings, and the upstream "Other Lists" and "Resources" sections (those links are not imported as projects). |
| `data/validation-report.json` | Validation problems and how each non-GitHub entry was resolved. |
| `data/source-overrides.json` | Optional hand-verified source mappings for entries the crawler cannot discover on its own, such as a site that blocks bots. Each override names a GitHub repo or a release-notes URL and records why it was chosen. |
| `dist/data/search-index.json` | Generated at site build time. Indexes name, description, categories, tags, and repo owner. |
| `dist/README.md` | Generated awesome-dotnet Markdown list from the catalog, Other Lists, and Resources. |
| `dist/sitemap.xml` | Generated sitemap of public pages, using `https://awesome-dotnet.dev` as the base URL. |
| `dist/robots.txt` | Generated crawl rules that allow public pages and point to the sitemap. |

### Import rules

These rules describe the archived one-time import.

- The upstream snapshot is pinned to [`dfff3b82`](https://github.com/quozd/awesome-dotnet/commit/dfff3b828881f991142d7b0eb7e574fcc51d7f71).
- `##` headings are categories. `###` headings under GUI are subcategories.
- Original names, URLs, descriptions, and bold tags are kept.
- Known quirks are recovered and listed in the parse report: the malformed FreeSql URL, the ServiceStack.Text link missing `(`, nested brackets in `ASP.NET [Core]`, indented sub-entries, and entries listed in more than one category.
- Anything that cannot be parsed is reported, not dropped.
- `# Other Lists` and `# Resources` are kept out of the project catalog.
- Two entries are excluded entirely: the C# Style Guide on stackoverflow.com and the C# Coding Conventions on docs.microsoft.com.

### Validation rules

These rules describe how the archived crawler checked imported entries.

- GitHub repositories: archived flag, latest default-branch commit, and latest issue or pull-request update.
- `github.io` pages: resolve a source repository from page links or the `{owner}.github.io/{repo}` pattern, then apply the GitHub rule. If no repository is found, treat the page as a website.
- GitLab and Bitbucket: last commit date, plus issue/merge-request or pull-request activity when available.
- Visual Studio Marketplace: use a linked source repository when present, otherwise the listing's last-updated date.
- SourceForge: the newer of the latest file release or code commit.
- Other websites: check that the link works, then look for a linked GitHub repository (including links in the page scripts), a repo whose homepage matches the project site, a NuGet package publish date, or a changelog/release-notes date. If the listed URL is missing, the site origin is tried once. `data/source-overrides.json` covers a few entries that still cannot be discovered automatically.
- Archived repositories stay listed and keep a separate archived flag. Archive state alone does not change the maintenance tag.

## Build and run the site locally

The site is plain HTML, CSS, and JavaScript. A small .NET site builder copies the static files, publishes the catalog JSON, writes `data/search-index.json`, generates a README in the original awesome-dotnet Markdown format, writes `sitemap.xml` and `robots.txt`, and applies public page titles, descriptions, and canonical URLs. The catalog, About, and Data pages follow the visitor's system color scheme by default, and a header toggle switches between light and dark. The choice is stored in `localStorage`.

From the repository root:

```bash
dotnet run --project src/AwesomeDotnet.SiteBuilder
python3 -m http.server --directory dist 8080
```

Then open `http://localhost:8080/`. The About page is at `/about/`, and the public data files are listed at `/files/`.

The builder reads `data/*.json` as they are.

The public site version lives in `site/version.txt`. Bump that file by hand when the site has a functional change. Builds, commits, and deploys do not change it. The site builder writes that value into each page footer.

Azure Static Web Apps hosts the `dist/` output and the managed API. `site/staticwebapp.config.json` is copied into that output.

## Submissions

The submissions flow accepts **new project submissions**. There is no submitter revise form. Signed-in GitHub users can also report a problem with a listed project. Reviewers revise a published listing from `/review/edit/`. Phase 3 adds AI review in shadow mode. Phase 4 adds human review, appeals, an audit trail, and batched catalog publishing.

Signed-out visitors who open **Submit** first see a public landing page at `/submit/`. That page lists listing qualifications, explains GitHub sign-in, and offers Accept or Cancel. Accept continues to GitHub sign-in and then to the form at `/submit/form/`. Cancel returns to the catalog. Signed-in visitors who open `/submit/` are sent on to the form. The submissions API still requires a signed-in GitHub account.

The form asks for:

- a title or package name
- a project URL, a NuGet URL, or both
- one to five proposed categories from the existing catalog
- optional license and commercial tags from the catalog tag list, up to five. The allowed stored values are the distinct catalog tags after merging `Free Lite versions` into `Free Lite version` and `Free Trial available` into `Free trial available`. `$` stays the stored commercial tag and is shown as Commercial.
- a short description of the project itself
- a rationale

URLs must be `https`. Field limits: URL 2048 characters, title 200, description 500, rationale 1000. Non-GitHub project URLs are allowed. GitHub-only checks run only when the project URL is a GitHub repository.

After the API stores a submission as `received`, a POST-triggered HTTP function runs the deterministic checks and saves the result. Each check is recorded as pass, warn, or fail with a reason. Any hard fail sets the state to `rejected_auto` and the submitter sees the reasons. Warnings are stored and do not reject. If every check finishes without a hard fail, the state becomes `pending`. If the checks cannot finish within the Static Web Apps API time limit, or an upstream call fails transiently, the submission stays `received` so it can be checked later.

AI review is a **separate** POST to `/api/submissions/{id}/ai-review`. Deterministic checks already use most of the 45-second Static Web Apps API budget (`SUBMISSION_CHECK_BUDGET_SECONDS`, default 32). A Foundry call plus GitHub fact collection would not fit safely in the same request, so the form starts AI review only after checks return `pending`. The submitter never sees the AI verdict.

The submitter can open **My submissions** to see only their own records, including the outcome and any reviewer rejection reason. AI opinions and reasons are not shown to submitters. A rejected submission can be appealed once.

### AI review (Phase 3)

The reviewer standards live in [`docs/listing-standards.md`](docs/listing-standards.md) (version `2026-12-24.3`). The prompt loads that file. Code checks facts. The model returns structured opinions for community usefulness and documentation quality, plus an overall recommendation.

- Target: Microsoft Foundry, model GPT-6 Luna, Central US, Global Standard deployment. The app reads the endpoint and deployment name from settings; it does not create Azure resources.
- One model call per submission, with at most one retry on a transient failure. README input is truncated (`AI_README_MAX_CHARS`, default 8000). The model cannot call tools.
- Submitter text, README content, and project pages are treated as untrusted. Instructions stay in the system message. Invalid output or a failed call routes to a person.
- If Foundry settings are missing, the submission stays in its current state and the missing configuration is recorded on the stored review. The API does not crash.
- `AI_REVIEW_SHADOW_MODE` defaults to `true`. In shadow mode the verdict is stored and a human decides everything. Nothing is auto-accepted or published.
- After shadow mode is turned off, a clear pass can move the submission to `accepted`. A recorded prompt-injection signal keeps the submission pending for a person and cannot be auto-accepted. The record stays available for further review. Accepted records store `catalogPublishStatus: not_published` until the batch publish workflow runs.
- Non-GitHub submissions always go to a person. Commercial or proprietary submissions always go to manual review.
- Tests are not a listing requirement. Missing tests do not reject a project.
- Stability is scored in code from version, open issues, optional coverage, and whether tests are present in the repository or mentioned in the README. See the standards document. Adjust `AI_STABILITY_MIN_SCORE` if needed.
- AI opinions are stored on the submission blob and returned only from reviewer endpoints. Mark is the only reviewer for now. Set `REVIEWER_GITHUB_LOGINS` to his GitHub login.

### Human review, appeals, and audit (Phase 4)

The reviewer pages are `/review/` and `/review/detail/?id=`. Static Web Apps requires a signed-in GitHub account for those pages and for `/api/review*`. The API also requires the login to be listed in `REVIEWER_GITHUB_LOGINS`.

The queue lists everything waiting on a person: pending submissions, auto-rejections, non-GitHub submissions, commercial or proprietary submissions, appeals, and auto-accepted submissions. Appeals are marked clearly. Auto-accepted submissions stay in the queue after they are published so a reviewer can still look at them.

The detail view shows the submitter fields, each deterministic check with its result and reason, the stability score and its components, AI opinions and reasons, injection flags if any, a README excerpt, and the audit trail. Submitter and repository text is rendered as plain text.

Reviewer actions:

- `POST /api/review/submissions/{id}/approve` records `approved` with `catalogPublishStatus: not_published`. Approval does not change the submitter's tags.
- `POST /api/review/submissions/{id}/tags` is refused. Reviewers cannot change submission tags; those tags can be a reason for rejection.
- `POST /api/review/submissions/{id}/reject` requires a reason and records `rejected`.

There is no request-changes action. Every state change writes an audit record (who, when, from/to state, reason) on the submission and in a sibling audit blob.

A submitter whose submission was rejected, automatically or by a reviewer, can appeal once from My submissions:

- `POST /api/submissions/{id}/appeal`

Appeal text is limited to 500 characters. The appeal always goes to a person and appears in the queue as an appeal. The server rejects a second appeal.

Reviewer-only reads:

- `GET /api/review/submissions`
- `GET /api/review/submissions/{id}`

Stored submission blobs are read with defaults when fields that used to be required are missing, such as `submitterId` or `rationale` after a publish rewrite. One unreadable blob is skipped and does not fail the list. New incoming submissions still require those fields.

### Problem reports and catalog edits

Each catalog entry has a **Report a problem** link. Reporting requires the same GitHub sign-in as submissions. The reporter picks one reason: dead link, wrong category, needs a tag change, wrong or outdated description, duplicate, not a .NET project, or other. An optional note is limited to 500 characters. Reports are stored in the existing private submissions container under `reports/` and `report-audit/`. Submitting a report does not commit anything to the repository and does not change the listing.

Per-account report limits default to the same values as submissions: `REPORT_MAX_OPEN` (`3`) and `REPORT_MAX_PER_MONTH` (`10`). Account age and the submission deny list also apply. An account may have only one open report per project.

Open reports appear on `/review/` as their own list, with the project, reason, note, and reporter. Reported text is rendered as plain text and is never sent to the AI reviewer. The reviewer can dismiss a report or edit the catalog entry. **Edit this catalog entry** opens `/review/edit/?id=<projectId>&reportId=<reportId>`. After a successful save, including a pending deletion, the API dismisses only that originating report and the edit page returns to the review queue. Other open reports for the same project stay open. An edit opened without a report id does not dismiss anything. Dead-link reports have no special handling; the weekly recheck still marks a project Dead after 3 failed checks.

The reviewer can edit name, description, categories, URL, listing status, and catalog tags from `/review/edit/`. Categories and tags are chosen from chip lists, with at most five of each. The Categories list has a text filter and scrolls after about three rows; selected categories stay selected when the filter hides them. Tags must come from the allowed catalog tag list. A reviewer can also mark an entry for deletion. The API stores a pending edit in the same container under `catalog-edits/` with an audit record of what changed, who changed it, and when. One pending record exists per project, so a deletion mark and field edits share that record. Saving again without the deletion mark undoes the pending deletion. The publish workflow applies pending edits to `data/projects.json` together with approved submissions, including a manual run. Applying an edit updates only those listing fields and leaves recheck health fields in place. Applying a pending deletion removes the project from `data/projects.json` and drops matching rows from `data/status-history.json`, `data/validation-report.json`, and `data/source-overrides.json`. If a pending deletion and field edits are both stored, deletion wins on publish. Recheck continues to update status and health fields and does not overwrite edited name, description, category, URL, or tag values.

### Batch publishing

Approving a submission does not publish it immediately. The **Publish approved submissions and catalog edits** workflow runs `dotnet run --project src/AwesomeDotnet.Cli -- apply`, which adds unpublished catalog candidates to `data/projects.json` in the same record shape as the existing catalog, with `source` set to `submitted`, and applies pending reviewer edits. After a successful catalog commit it runs `mark-published`. It includes:

- submissions a reviewer approved (`approved`)
- submissions the AI review auto-accepted (`accepted`), once shadow mode is off

A candidate is published only when it is not yet published and a reviewer has not since rejected it. An auto-accepted submission with a prompt-injection signal is skipped and stays unpublished. The workflow commits when `data/projects.json` or the related catalog files changed and pushes to `main`. A push made with the repository `GITHUB_TOKEN` does not start the push-triggered Site workflow, so after a successful commit and push the publish workflow starts **Site** with `workflow_dispatch`. Site then rebuilds and deploys. Submissions are marked published only after that commit and push succeed. If the commit, push, or Site dispatch fails, they stay unpublished. If there is nothing to publish, the run exits without a commit or a Site dispatch, so it does not trigger a needless deploy.

The workflow runs on a weekly schedule and can also be started by hand:

1. Open the **Actions** tab.
2. Select **Publish approved submissions and catalog edits**.
3. Click **Run workflow**.

The schedule is Monday 06:00 UTC, which is Monday 12:00 AM US Central during CST and Monday 1:00 AM US Central during CDT.

The web app does not receive a GitHub write token. The workflow uses the repository `GITHUB_TOKEN` with `contents: write` and `actions: write`. `actions: write` is only used to start the Site workflow after a catalog commit is pushed. The Site workflow accepts `workflow_dispatch` for that handoff and still deploys only from `main`.

### Catalog recheck

The **Recheck catalog** workflow runs `dotnet run --project src/AwesomeDotnet.Cli -- recheck` and rechecks every existing project in `data/projects.json` in place. It refreshes maintenance and archived status, records listing-status changes in `data/status-history.json`, and never adds or removes catalog entries. It runs on Monday 09:00 UTC and can also be started by hand from the Actions tab. After a catalog commit it starts **Site** the same way the publish workflow does. The workflow uses the repository `GITHUB_TOKEN` with `contents: write` and `actions: write`.

Local recheck options are the same as the CLI help: `--data-dir`, `--reference-date`, `--window-days`, and `--http-delay-ms`. `GITHUB_TOKEN` (or `GH_TOKEN`) is recommended.

Add this repository secret before the first publish run:

| Secret or variable | Required | Notes |
| --- | --- | --- |
| `SUBMISSIONS_STORAGE_CONNECTION_STRING` | Yes | Repository secret. Read/write access to the private submissions container so the workflow can list approved records and mark them published. |
| `SUBMISSIONS_CONTAINER_NAME` | No | Optional repository variable. Defaults to `submissions`. |

### Spam limits

These defaults apply per GitHub account. Override them with application settings.

| Setting | Default | Meaning |
| --- | --- | --- |
| `SUBMISSION_MAX_OPEN` | `3` | Maximum submissions in `received`, `pending`, or `appealed` |
| `SUBMISSION_MAX_PER_MONTH` | `10` | Maximum submissions created in the last 30 days |
| `REPORT_MAX_OPEN` | `3` | Maximum open problem reports per account |
| `REPORT_MAX_PER_MONTH` | `10` | Maximum problem reports created in the last 30 days |
| `SUBMISSION_MIN_ACCOUNT_AGE_DAYS` | `30` | Minimum GitHub account age |
| `SUBMISSION_DENIED_GITHUB_LOGINS` | empty | Comma-separated GitHub logins that cannot submit. Matching is case-insensitive. |
| `SUBMISSION_DENIED_URLS` | empty | Comma-separated project or NuGet URLs that are rejected. Matching uses the normalized GitHub repo, NuGet package id, and canonical URL key. |
| `SUBMISSION_CHECK_BUDGET_SECONDS` | `32` | Time budget for checks inside the 45-second API limit |
| `AI_REVIEW_BUDGET_SECONDS` | `32` | Time budget for the separate AI review request |
| `AI_REVIEW_SHADOW_MODE` | `true` | When true, AI verdicts are recorded and a person decides |
| `AI_README_MAX_CHARS` | `8000` | Maximum README characters sent to the model |
| `AI_STABILITY_MIN_SCORE` | `50` | Minimum stability score for a clear pass after shadow mode is off |

### Deterministic checks

- Each supplied URL resolves over https, follows redirects, and returns 2xx.
- The project is not already listed or pending. Matching uses the normalized GitHub repo (`github:owner/repo`) and the final URL after redirects. NuGet package ids are matched the same way.
- A signed-in GitHub login on `SUBMISSION_DENIED_GITHUB_LOGINS` cannot submit. A project URL or NuGet URL that matches `SUBMISSION_DENIED_URLS` is rejected, including equivalent GitHub, NuGet, or canonical URL forms and the final URL after redirects.
- Duplicate check against the committed catalog JSON in `data/projects.json`.
- For GitHub project URLs: the repository exists and is public, is not archived, has a detected license, and has a README.
- For a NuGet URL: the package exists on nuget.org.

### Azure settings Mark must add

Do not commit these values. Add them as Static Web Apps application settings:

| Setting | Required | Notes |
| --- | --- | --- |
| `SUBMISSIONS_STORAGE_CONNECTION_STRING` | Yes | Connection string for storage account `awesomedotnetstorage`. The API reads and writes private blobs; it does not create the production container. |
| `SUBMISSIONS_CONTAINER_NAME` | No | Defaults to `submissions`. The private container must already exist. |
| `GITHUB_TOKEN` | Recommended | Raises GitHub API rate limits for account-age, repository, license, and README checks. |
| `SUBMISSION_MAX_OPEN` | No | Default `3`. |
| `SUBMISSION_MAX_PER_MONTH` | No | Default `10`. |
| `REPORT_MAX_OPEN` | No | Default `3`. Maximum open problem reports per account. |
| `REPORT_MAX_PER_MONTH` | No | Default `10`. Maximum problem reports created in the last 30 days. |
| `SUBMISSION_MIN_ACCOUNT_AGE_DAYS` | No | Default `30`. |
| `SUBMISSION_DENIED_GITHUB_LOGINS` | No | Comma-separated GitHub logins that cannot submit. Empty by default. Matching is case-insensitive. |
| `SUBMISSION_DENIED_URLS` | No | Comma-separated project or NuGet URLs that are rejected. Empty by default. Equivalent GitHub repos, NuGet package ids, and canonical URLs still match. |
| `SUBMISSION_CHECK_BUDGET_SECONDS` | No | Default `32`. |
| `FOUNDRY_ENDPOINT` | Yes, for AI review | Foundry resource endpoint, for example `https://YOUR-RESOURCE.openai.azure.com` or `https://YOUR-RESOURCE.services.ai.azure.com`. |
| `FOUNDRY_DEPLOYMENT_NAME` | Yes, for AI review | Deployment name for GPT-6 Luna. Default `gpt-6-luna`. Deploy it in Central US as Global Standard. |
| `FOUNDRY_API_KEY` | Yes, unless managed identity is used | Foundry API key. Do not commit this value. |
| `FOUNDRY_USE_MANAGED_IDENTITY` | No | Set `true` to call Foundry with the app's managed identity instead of a key. The identity needs the Cognitive Services OpenAI User role, or the equivalent Foundry inference role. |
| `AI_REVIEW_SHADOW_MODE` | No | Default `true`. Set `false` only when ready to auto-accept clear passes. |
| `AI_REVIEW_BUDGET_SECONDS` | No | Default `32`. |
| `AI_README_MAX_CHARS` | No | Default `8000`. |
| `AI_STABILITY_MIN_SCORE` | No | Default `50`. |
| `REVIEWER_GITHUB_LOGINS` | Yes, to review | Comma-separated GitHub logins allowed to call `/api/review/*` and use `/review/`. |
| `LISTING_STANDARDS_PATH` | No | Override path to the listing standards document. |

The storage account and private `submissions` container are assumed to exist already. This repository does not create or change Azure resources. If Foundry settings are absent, submissions still store and run deterministic checks; AI review records the missing configuration and leaves the submission pending.

### Run submissions locally

1. Copy `src/AwesomeDotnet.Api/local.settings.json.example` to `src/AwesomeDotnet.Api/local.settings.json`. Do not commit that file.
2. For a no-Azure local store, leave `SUBMISSIONS_STORAGE_CONNECTION_STRING` empty and keep `SUBMISSIONS_LOCAL_DIRECTORY` at `.local/submissions`. To use Azurite instead, set the connection string to `UseDevelopmentStorage=true`.
3. Optionally set `GITHUB_TOKEN` in the local settings file or the environment.
4. Install [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local) and, if you want GitHub sign-in locally, the [Static Web Apps CLI](https://azure.github.io/static-web-apps-cli/).

Build the site, then start the API:

```bash
dotnet run --project src/AwesomeDotnet.SiteBuilder
cd src/AwesomeDotnet.Api
func start
```

In another terminal, serve the site or start the SWA emulator:

```bash
npx @azure/static-web-apps-cli start dist --api-location src/AwesomeDotnet.Api
```

Open `/submit/`, `/submissions/`, and `/review/`. Signed-out visitors see the submit landing page first. With the SWA CLI, use `/.auth/login/github`. Without the emulator, the API accepts a development-only `x-local-github-login` header when `AZURE_FUNCTIONS_ENVIRONMENT` is `Development`. The submit pages can send that header if you set `localStorage["awesome-dotnet-local-login"]` to a real GitHub login, because the account-age check still calls GitHub.

`python3 -m http.server --directory dist 8080` still previews the catalog, but it does not run the submissions API.

## Tests

```bash
dotnet test
node --test tests/site/*.test.mjs
```

Site builder tests generate the search index and README from JSON fixtures and from the committed catalog. API tests cover submission checks. Core tests cover maintenance rules, URL normalization, name matching, release-date parsing, and applying catalog edits. Client tests cover search, category and tag filters, archived/dead visibility, and safe URL checks. Archived crawler tests live under `archive/` and sit outside `dotnet test`.

## Credit

Based on [awesome-dotnet](https://github.com/quozd/awesome-dotnet) by Vitali Fokin and contributors, CC0.
