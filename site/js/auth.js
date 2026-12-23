export async function getSignedInUser() {
  try {
    const response = await fetch("/.auth/me", { credentials: "include" });
    if (!response.ok) {
      return null;
    }

    const payload = await response.json();
    const principal = payload?.clientPrincipal;
    if (!principal?.userDetails) {
      return null;
    }

    return {
      login: principal.userDetails,
      userId: principal.userId
    };
  } catch {
    return null;
  }
}

export async function apiFetch(path, options = {}) {
  const headers = new Headers(options.headers ?? {});
  if (!headers.has("Accept")) {
    headers.set("Accept", "application/json");
  }

  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (localLogin) {
    headers.set("x-local-github-login", localLogin);
  }

  return fetch(path, {
    ...options,
    headers,
    credentials: "include"
  });
}
