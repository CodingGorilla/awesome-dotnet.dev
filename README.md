# Awesome .NET

[Awesome .NET](https://awesome-dotnet.dev) is a searchable catalog of .NET libraries, tools, and frameworks that make a .NET developer's life easier. The community can keep the catalog current by submitting new projects.

Visit the site: **https://awesome-dotnet.dev**

## What the site is for

The catalog helps .NET developers find libraries, tools, frameworks, and related software. Each listing keeps a name, URL, description, categories, and tags. Visitors can search and filter the public catalog. Signed-in GitHub users can suggest a new project or report a problem with a listed one.

The catalog started from the public [awesome-dotnet](https://github.com/quozd/awesome-dotnet) list and is maintained independently from that list.

## View and use the catalog

Open https://awesome-dotnet.dev to browse the catalog.

- **Search** names, descriptions, categories, tags, and repository owners. Results update as you type.
- **Categories** filter the list, including GUI subcategories. Selecting more than one category shows projects in any of the selected categories. Choosing a parent category also includes its subcategories.
- **License and commercial tags** narrow the list. Selecting more than one tag shows projects that have any of the selected tags. The stored `$` tag is shown as **Commercial**.
- **Sort** by name or by recently added. When you search and sort by name, matching projects are ranked by relevance.
- **Hide archived** and **Hide dead** control whether those listings appear. Dead projects are hidden by default.
- Each project card shows one status badge: **Dead** if the listing is dead, otherwise **Archived** if the project is archived, otherwise the maintenance label **Active**, **No longer maintained**, or **Unknown**. License and commercial tags appear as badges on the right of the card.
- **Light and dark mode** follow the system color scheme until you use the header toggle. The site remembers that choice.
- The **Data** page lists the public catalog files, including the project JSON, categories, search index, and a generated Markdown list of the catalog.

## Submit a new project

Submissions are for **new projects only**. A project that is already listed, or already waiting in review, cannot be submitted again.

1. Open [Submit](https://awesome-dotnet.dev/submit/).
2. Read the qualifications and sign-in notes, then accept to continue.
3. Sign in with GitHub. GitHub sign-in is required.
4. Complete the form at `/submit/form/`.

Only publicly available GitHub data is requested. The site does not ask for private repositories, private profile fields, or permission to change a GitHub account. Sign-in ties each submission to a GitHub account so the site can apply spam limits and so you can see the status of your own submissions.

The form asks for:

- a title or package name
- a project URL, a NuGet URL, or both
- one to five proposed categories from the existing catalog
- optional license and commercial tags from the catalog tag list, up to five
- a short description of the project itself
- a rationale for why the project should be listed

URLs must use `https`. At least one URL is required. Non-GitHub project URLs are allowed.

After you submit, open [My submissions](https://awesome-dotnet.dev/submissions/) to see only your records, including the outcome and any reviewer rejection reason. A rejected submission can be appealed once from that page.

## Report a problem with a listed project

Each catalog entry has a **Report a problem** link. Reporting also requires GitHub sign-in.

Choose one reason: dead link, wrong category, needs a tag change, wrong or outdated description, duplicate, not a .NET project, or other. An optional note is limited to 500 characters. A report does not change the listing by itself. A reviewer decides what to do.

## Acceptance criteria

Use the same qualifications as the [submit landing page](https://awesome-dotnet.dev/submit/).

Automatic checks look for:

- A working https link for the project URL, the NuGet URL, or both.
- The project is not already listed, and no matching submission is already open or pending.
- For a GitHub repository: it is public, not archived, has a detected license, and has a README.

A listed project should also show recent activity. The catalog treats a project as active when it has had a commit or issue/pull-request activity in the last year.

Other general rules of thumb:

- Generally useful to the community
- Actively maintained (even if that just means acknowledging open issues when they arise)
- Stable
- Documented

Proprietary or commercial projects also need:

- A publicly available community forum or other place for discussion and support
- At least 1 year on the market
- A free trial or preview

Tag commercial projects with [$]. If a project is proprietary but free to use, use [Proprietary] and [Free]. If it has a free-for-OSS version, use [Free for OSS].

## Credit

Based on [awesome-dotnet](https://github.com/quozd/awesome-dotnet) by Vitali Fokin and contributors, released under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). This project is not affiliated with or endorsed by the original maintainers. Catalog data is also released under CC0.
