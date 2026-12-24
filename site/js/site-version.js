(async function showSiteVersion() {
  const targets = document.querySelectorAll("[data-site-version]");
  if (!targets.length) {
    return;
  }

  try {
    const response = await fetch("/version.txt");
    if (!response.ok) {
      return;
    }
    const version = (await response.text()).trim();
    if (!version) {
      return;
    }
    for (const target of targets) {
      target.textContent = version;
    }
  } catch {
    // Keep any version already written into the page.
  }
})();
