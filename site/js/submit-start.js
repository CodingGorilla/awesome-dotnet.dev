import { getSignedInUser } from "./auth.js";

const authStatus = document.querySelector("#auth-status");
const landing = document.querySelector("#landing");

async function init() {
  const user = await getSignedInUser();
  const localLogin = window.localStorage.getItem("awesome-dotnet-local-login");
  if (user || localLogin) {
    window.location.replace("/submit/form/");
    return;
  }

  authStatus.textContent = "You are not signed in.";
  landing.hidden = false;
}

init().catch((error) => {
  authStatus.textContent = error.message;
  landing.hidden = false;
});
