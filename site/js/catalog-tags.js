export const COMMERCIAL_TAG_VALUE = "$";
export const MAX_SELECTIONS = 5;

export const CATALOG_TAGS = [
  { value: "$", label: "Commercial" },
  { value: "Connects to Proprietary Service", label: "Connects to Proprietary Service" },
  { value: "Free", label: "Free" },
  { value: "Free Edition", label: "Free Edition" },
  { value: "Free for Individuals and Small Businesses", label: "Free for Individuals and Small Businesses" },
  { value: "Free for non-commercial use", label: "Free for non-commercial use" },
  { value: "Free for OSS", label: "Free for OSS" },
  { value: "Free for Public/OSS", label: "Free for Public/OSS" },
  { value: "Free for single-deployment/non-SaaS", label: "Free for single-deployment/non-SaaS" },
  { value: "Free Lite version", label: "Free Lite version" },
  { value: "Free Tier", label: "Free Tier" },
  { value: "Free trial available", label: "Free trial available" },
  { value: "Free version available", label: "Free version available" },
  { value: "Proprietary", label: "Proprietary" },
  { value: "Source Available", label: "Source Available" }
];

const KNOWN_TAGS = new Set([
  ...CATALOG_TAGS.map((item) => item.value),
  "Commercial",
  "Free Lite versions",
  "Free Trial available"
]);

export function displayTag(tag) {
  return tag === COMMERCIAL_TAG_VALUE ? "Commercial" : tag;
}

export function canonicalizeTag(tag) {
  if (tag === "Free Lite versions") return "Free Lite version";
  if (tag === "Free Trial available") return "Free trial available";
  return tag;
}

export function isAllowedTag(tag) {
  return CATALOG_TAGS.some((item) => item.value === tag);
}

export function stripCatalogBracketTags(description) {
  const source = String(description ?? "");
  let result = "";
  let index = 0;
  while (index < source.length) {
    const length = tagGroupLength(source, index);
    if (length > 0) {
      index += length;
      continue;
    }
    result += source[index];
    index += 1;
  }

  return result
    .replace(/[ \t]{2,}/g, " ")
    .replace(/\s+and\s*$/i, "")
    .replace(/\s+([.,;:])/g, "$1")
    .trim();
}

function tagGroupLength(text, start) {
  let index = start;
  let bold = false;
  if (text.startsWith("**", index)) {
    bold = true;
    index += 2;
  }

  let tagsRead = 0;
  while (text[index] === "[") {
    const tagLength = knownTagLength(text, index);
    if (!tagLength) {
      return 0;
    }
    index += tagLength;
    tagsRead += 1;
  }

  if (!tagsRead) {
    return 0;
  }

  if (bold) {
    if (!text.startsWith("**", index)) {
      return 0;
    }
    index += 2;
  }

  return index - start;
}

function knownTagLength(text, start) {
  if (text[start] !== "[") {
    return 0;
  }

  if (text[start + 1] === "[") {
    const closeInner = text.indexOf("]", start + 2);
    if (closeInner < 0 || text[closeInner + 1] !== "(") {
      return 0;
    }
    const closeUrl = text.indexOf(")", closeInner + 2);
    if (closeUrl < 0 || text[closeUrl + 1] !== "]") {
      return 0;
    }
    const linkedTag = text.slice(start + 2, closeInner);
    return KNOWN_TAGS.has(linkedTag) ? closeUrl + 2 - start : 0;
  }

  const close = text.indexOf("]", start + 1);
  if (close < 0) {
    return 0;
  }
  const tag = text.slice(start + 1, close);
  return KNOWN_TAGS.has(tag) ? close + 1 - start : 0;
}
