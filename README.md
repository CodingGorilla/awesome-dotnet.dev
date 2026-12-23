# awesome-dotnet.dev

Self-maintained, searchable mirror of the unmaintained [awesome-dotnet](https://github.com/quozd/awesome-dotnet) list.

This repository contains:

- A crawler that imports the original list, validates every entry, writes JSON catalog files, and exits. It is started by hand only. It is not scheduled.
- A static site that reads those committed JSON files, with client-side search and filters. The site builder does not run the crawler and does not contact GitHub.

Based on [awesome-dotnet](https://github.com/quozd/awesome-dotnet) by Vitali Fokin and contributors, released under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). This project is not affiliated with or endorsed by the original maintainers. The catalog data in `data/` is also released under CC0.

## Requirements

- .NET 10 SDK
- A GitHub token in `GITHUB_TOKEN` (recommended). Authenticated GitHub API calls have a much higher rate limit. The crawler still runs without a token, but GitHub may throttle it.

## Run the crawler locally

From the repository root:

```bash
export GITHUB_TOKEN=ghp_your_token_here   # optional but recommended; never commit this
dotnet run --project src/AwesomeDotnet.Crawler
```

The crawler downloads the upstream README pinned to commit `dfff3b82` (26 March 2026), parses categories and entries, validates every imported project, writes JSON files under `data/`, and exits.

Useful options:

```bash
dotnet run --project src/AwesomeDotnet.Crawler -- --help
dotnet run --project src/AwesomeDotnet.Crawler -- --reference-date 2026-12-23 --window-days 365
dotnet run --project src/AwesomeDotnet.Crawler -- --readme-file /path/to/README.md --skip-validation
```

`--reference-date` is the end of the maintenance window. `--window-days` defaults to 365, so the default cutoff is one year before the run. An entry is tagged `no-longer-maintained` only when it has had **no commits and no issue or pull-request activity** since that cutoff. Otherwise it is `active`. If no usable activity date can be found, the entry is tagged `unknown`.

Re-running the crawler updates existing projects in place, keeps their ids, appends a record to `data/crawler-runs.json`, and records status changes in `data/status-history.json`. It does not duplicate entries.

## Run the crawler from GitHub Actions

1. Open the **Actions** tab.
2. Select **Crawler**.
3. Click **Run workflow**.
4. Optionally set `reference_date` and `window_days`.

The workflow is `workflow_dispatch` only. It runs the crawler with the repository `GITHUB_TOKEN`, then commits changed files under `data/` back to the branch.

The workflow needs permission to write contents. That is set in `.github/workflows/crawler.yml`.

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

### Import rules

- The upstream snapshot is pinned to [`dfff3b82`](https://github.com/quozd/awesome-dotnet/commit/dfff3b828881f991142d7b0eb7e574fcc51d7f71).
- `##` headings are categories. `###` headings under GUI are subcategories.
- Original names, URLs, descriptions, and bold tags are kept.
- Known quirks are recovered and listed in the parse report: the malformed FreeSql URL, the ServiceStack.Text link missing `(`, nested brackets in `ASP.NET [Core]`, indented sub-entries, and entries listed in more than one category.
- Anything that cannot be parsed is reported, not dropped.
- `# Other Lists` and `# Resources` are kept out of the project catalog.
- Two entries are excluded entirely: the C# Style Guide on stackoverflow.com and the C# Coding Conventions on docs.microsoft.com.

### Validation rules

- GitHub repositories: archived flag, latest default-branch commit, and latest issue or pull-request update.
- `github.io` pages: resolve a source repository from page links or the `{owner}.github.io/{repo}` pattern, then apply the GitHub rule. If no repository is found, treat the page as a website.
- GitLab and Bitbucket: last commit date, plus issue/merge-request or pull-request activity when available.
- Visual Studio Marketplace: use a linked source repository when present, otherwise the listing's last-updated date.
- SourceForge: the newer of the latest file release or code commit.
- Other websites: check that the link works, then look for a linked GitHub repository (including links in the page scripts), a repo whose homepage matches the project site, a NuGet package publish date, or a changelog/release-notes date. If the listed URL is missing, the site origin is tried once. `data/source-overrides.json` covers a few entries that still cannot be discovered automatically.
- Archived repositories stay listed and keep a separate archived flag. Archive state alone does not change the maintenance tag.

## Build and run the site locally

The site is plain HTML, CSS, and JavaScript. A small .NET site builder copies the static files, publishes the catalog JSON, writes `data/search-index.json`, and generates a README in the original awesome-dotnet Markdown format. The catalog, About, and Data pages follow the visitor's system color scheme by default, and a header toggle switches between light and dark. The choice is stored in `localStorage`.

From the repository root:

```bash
dotnet run --project src/AwesomeDotnet.SiteBuilder
python3 -m http.server --directory dist 8080
```

Then open `http://localhost:8080/`. The About page is at `/about/`, and the public data files are listed at `/files/`.

The builder reads `data/*.json` as they are. Do not re-run the crawler just to preview the site.

Azure Static Web Apps can host the `dist/` output. `site/staticwebapp.config.json` is copied into that output. Deployment is not configured in this repository.

## Tests

```bash
dotnet test
node --test tests/site/*.test.mjs
```

Parser, maintenance-rule, URL, merge, and re-run tests use fixtures and do not need network access. Site builder tests generate the search index and README from JSON fixtures and from the committed catalog. Client tests cover search, category and tag filters, archived/dead visibility, and safe URL checks.

## Credit

Based on [awesome-dotnet](https://github.com/quozd/awesome-dotnet) by Vitali Fokin and contributors, CC0.
