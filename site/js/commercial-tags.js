export const COMMERCIAL_TAGS = [
  { value: "$", label: "Commercial ($)" },
  { value: "Proprietary", label: "Proprietary" },
  { value: "Free", label: "Free" },
  { value: "Free for OSS", label: "Free for OSS" },
  { value: "Free for non-commercial use", label: "Free for non-commercial" }
];

export function isStandardCommercialTag(tag) {
  return COMMERCIAL_TAGS.some((item) => item.value === tag);
}

export function otherTags(tags) {
  return (tags ?? []).filter((tag) => !isStandardCommercialTag(tag));
}

export function renderCommercialTagCheckboxes(container, selected = [], { disabled = false } = {}) {
  container.replaceChildren();
  const selectedTags = new Set(selected ?? []);
  for (const item of COMMERCIAL_TAGS) {
    const label = document.createElement("label");
    const input = document.createElement("input");
    input.type = "checkbox";
    input.name = "commercialTags";
    input.value = item.value;
    input.checked = selectedTags.has(item.value);
    input.disabled = disabled;
    label.appendChild(input);
    label.appendChild(document.createTextNode(` ${item.label}`));
    container.appendChild(label);
  }
}

export function readCommercialTags(container) {
  return [...container.querySelectorAll("input[name=commercialTags]:checked")].map((input) => input.value);
}

export function createCommercialTagFieldset(selected = [], { disabled = false } = {}) {
  const fieldset = document.createElement("fieldset");
  const legend = document.createElement("legend");
  legend.textContent = "License and commercial tags";
  fieldset.appendChild(legend);
  const list = document.createElement("div");
  list.className = "commercial-tag-list";
  renderCommercialTagCheckboxes(list, selected, { disabled });
  fieldset.appendChild(list);
  const hint = document.createElement("p");
  hint.className = "hint";
  hint.textContent = "Checked boxes add the matching catalog tag. Other existing tags stay in place.";
  fieldset.appendChild(hint);
  return fieldset;
}
