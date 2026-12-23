const MARKDOWN_LINK = /\[([^\]]+)\]\((https?:\/\/[^)\s]+)\)/g;
const BOLD = /\*\*(.+?)\*\*/g;

export function isSafeHttpUrl(value) {
  if (typeof value !== "string" || value.trim() === "") {
    return false;
  }

  try {
    const url = new URL(value);
    return url.protocol === "http:" || url.protocol === "https:";
  } catch {
    return false;
  }
}

export function appendSafeText(parent, text) {
  parent.appendChild(document.createTextNode(text ?? ""));
}

export function renderCatalogText(parent, text) {
  const source = text ?? "";
  let cursor = 0;
  const pattern = new RegExp(`${MARKDOWN_LINK.source}|${BOLD.source}`, "g");
  let match;

  while ((match = pattern.exec(source)) !== null) {
    if (match.index > cursor) {
      appendSafeText(parent, source.slice(cursor, match.index));
    }

    if (match[1] !== undefined && match[2] !== undefined) {
      if (isSafeHttpUrl(match[2])) {
        const link = document.createElement("a");
        link.href = match[2];
        link.rel = "noopener noreferrer";
        link.target = "_blank";
        renderCatalogText(link, match[1]);
        parent.appendChild(link);
      } else {
        appendSafeText(parent, match[0]);
      }
    } else if (match[3] !== undefined) {
      const strong = document.createElement("strong");
      renderCatalogText(strong, match[3]);
      parent.appendChild(strong);
    } else {
      appendSafeText(parent, match[0]);
    }

    cursor = match.index + match[0].length;
  }

  if (cursor < source.length) {
    appendSafeText(parent, source.slice(cursor));
  }
}

export function createExternalLink(href, label) {
  const link = document.createElement("a");
  if (isSafeHttpUrl(href)) {
    link.href = href;
    link.rel = "noopener noreferrer";
    link.target = "_blank";
  } else {
    link.href = "#";
    link.setAttribute("aria-disabled", "true");
  }
  appendSafeText(link, label);
  return link;
}
