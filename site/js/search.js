const TOKEN_SPLIT = /[^\p{L}\p{N}+#.$]+/u;

export function tokenize(value) {
  return String(value ?? "")
    .toLowerCase()
    .split(TOKEN_SPLIT)
    .map((token) => token.trim())
    .filter(Boolean);
}

export function documentHaystacks(doc) {
  return {
    name: String(doc.name ?? "").toLowerCase(),
    description: String(doc.description ?? "").toLowerCase(),
    categories: (doc.categories ?? []).join(" ").toLowerCase(),
    tags: [...(doc.tags ?? []), ...(doc.tags ?? []).map((tag) => tag === "$" ? "Commercial" : tag)].join(" ").toLowerCase(),
    owner: String(doc.owner ?? "").toLowerCase(),
    repo: String(doc.normalizedRepo ?? "").toLowerCase()
  };
}

export function scoreDocument(doc, queryTokens) {
  if (queryTokens.length === 0) {
    return 1;
  }

  const fields = documentHaystacks(doc);
  let score = 0;

  for (const token of queryTokens) {
    let tokenScore = 0;

    if (fields.name === token) {
      tokenScore += 120;
    } else if (fields.name.startsWith(token)) {
      tokenScore += 80;
    } else if (fields.name.includes(token)) {
      tokenScore += 50;
    }

    if (fields.owner === token) {
      tokenScore += 40;
    } else if (fields.owner.includes(token) || fields.repo.includes(token)) {
      tokenScore += 24;
    }

    if (fields.categories.split(" ").includes(token) || fields.categories.includes(token)) {
      tokenScore += 20;
    }

    if (fields.tags.split(" ").includes(token) || fields.tags.includes(token)) {
      tokenScore += 18;
    }

    if (fields.description.includes(token)) {
      tokenScore += 8;
    }

    if (tokenScore === 0) {
      return 0;
    }

    score += tokenScore;
  }

  if (doc.archived) {
    score *= 0.85;
  }
  if (doc.status === "dead") {
    score *= 0.5;
  }

  return score;
}

export function categoryMatches(doc, selectedCategoryIds, categoriesById) {
  const selected = Array.isArray(selectedCategoryIds)
    ? selectedCategoryIds.filter(Boolean)
    : selectedCategoryIds
      ? [selectedCategoryIds]
      : [];
  if (!selected.length) {
    return true;
  }

  return selected.some((selectedCategoryId) => categoryIdMatches(doc, selectedCategoryId, categoriesById));
}

function categoryIdMatches(doc, selectedCategoryId, categoriesById) {
  if ((doc.categoryIds ?? []).includes(selectedCategoryId)) {
    return true;
  }

  const selected = categoriesById.get(selectedCategoryId);
  if (!selected || selected.parentId) {
    return false;
  }

  return (doc.categoryIds ?? []).some((id) => categoriesById.get(id)?.parentId === selectedCategoryId);
}

export function tagsMatch(doc, selectedTags) {
  if (!selectedTags.length) {
    return true;
  }

  const tags = new Set(doc.tags ?? []);
  return selectedTags.some((tag) => tags.has(tag));
}

export function visibilityMatch(doc, { hideArchived, hideDead }) {
  if (hideDead && doc.status === "dead") {
    return false;
  }
  if (hideArchived && (doc.archived || doc.status === "archived")) {
    return false;
  }
  return true;
}

export function compareDocuments(a, b, sort, scores) {
  if (sort === "recent") {
    const added = String(b.addedAt ?? "").localeCompare(String(a.addedAt ?? ""));
    if (added !== 0) {
      return added;
    }
    return (a.sourceLine ?? 0) - (b.sourceLine ?? 0);
  }

  if (sort === "relevance" && scores) {
    const scoreDiff = (scores.get(b.id) ?? 0) - (scores.get(a.id) ?? 0);
    if (scoreDiff !== 0) {
      return scoreDiff;
    }
  }

  return String(a.name ?? "").localeCompare(String(b.name ?? ""), undefined, { sensitivity: "base" });
}

export function filterAndSort(documents, options) {
  const {
    query = "",
    categoryId = "",
    categoryIds = [],
    tags = [],
    hideArchived = false,
    hideDead = true,
    sort = "name",
    categoriesById = new Map()
  } = options;

  const queryTokens = tokenize(query);
  const scores = new Map();
  const matched = [];

  for (const doc of documents) {
    if (!visibilityMatch(doc, { hideArchived, hideDead })) {
      continue;
    }
    if (!categoryMatches(doc, categoryIds.length ? categoryIds : categoryId, categoriesById)) {
      continue;
    }
    if (!tagsMatch(doc, tags)) {
      continue;
    }

    const score = scoreDocument(doc, queryTokens);
    if (score <= 0) {
      continue;
    }

    scores.set(doc.id, score);
    matched.push(doc);
  }

  const effectiveSort = queryTokens.length > 0 && sort === "name" ? "relevance" : sort;
  matched.sort((a, b) => compareDocuments(a, b, effectiveSort === "relevance" ? "relevance" : sort, scores));
  return matched;
}

export function collectTags(documents) {
  const counts = new Map();
  for (const doc of documents) {
    for (const tag of doc.tags ?? []) {
      counts.set(tag, (counts.get(tag) ?? 0) + 1);
    }
  }

  return [...counts.entries()]
    .sort((a, b) => a[0].localeCompare(b[0], undefined, { sensitivity: "base" }))
    .map(([tag, count]) => ({ tag, count }));
}
