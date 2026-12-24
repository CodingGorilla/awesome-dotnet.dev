import { MAX_SELECTIONS } from "./catalog-tags.js";

export function renderChipSelector(container, items, selected = [], {
  max = MAX_SELECTIONS,
  disabled = false,
  labelledBy
} = {}) {
  container.replaceChildren();
  container.classList.add("choice-chip-list");
  container.setAttribute("role", "group");
  if (labelledBy) {
    container.setAttribute("aria-labelledby", labelledBy);
  }

  const selectedValues = [];
  for (const value of selected ?? []) {
    if (value && !selectedValues.includes(value)) {
      selectedValues.push(value);
    }
  }

  for (const item of items) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "chip choice-chip" + (item.nested ? " is-nested" : "");
    button.dataset.value = item.value;
    button.textContent = item.label;
    const isSelected = selectedValues.includes(item.value);
    button.classList.toggle("is-selected", isSelected);
    button.setAttribute("aria-pressed", String(isSelected));
    container.appendChild(button);
  }

  syncChipSelector(container, { max, disabled });

  if (!disabled) {
    container.onclick = (event) => {
      const button = event.target.closest("button.choice-chip");
      if (!button || button.disabled) {
        return;
      }
      const pressed = button.getAttribute("aria-pressed") === "true";
      button.setAttribute("aria-pressed", String(!pressed));
      button.classList.toggle("is-selected", !pressed);
      syncChipSelector(container, { max, disabled });
    };
  } else {
    container.onclick = null;
  }
}

export function readChipSelector(container) {
  return [...container.querySelectorAll("button.choice-chip[aria-pressed='true']")]
    .map((button) => button.dataset.value)
    .filter(Boolean);
}

export function filterChipSelector(container, query) {
  const needle = String(query ?? "").trim().toLowerCase();
  for (const button of container.querySelectorAll("button.choice-chip")) {
    const selected = button.getAttribute("aria-pressed") === "true";
    const matches = !needle || (button.textContent ?? "").toLowerCase().includes(needle);
    button.hidden = !(matches || selected);
  }
}

export function syncChipSelector(container, { max = MAX_SELECTIONS, disabled = false } = {}) {
  const selectedCount = readChipSelector(container).length;
  for (const button of container.querySelectorAll("button.choice-chip")) {
    const selected = button.getAttribute("aria-pressed") === "true";
    const atLimit = !selected && selectedCount >= max;
    button.disabled = disabled || atLimit;
    button.setAttribute("aria-disabled", String(button.disabled));
  }
}
