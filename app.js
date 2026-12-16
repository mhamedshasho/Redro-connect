const pairingCode = document.getElementById("pairingCode");
const connectButton = document.getElementById("connectButton");
const connectionNotice = document.getElementById("connectionNotice");

pairingCode.addEventListener("input", () => {
  pairingCode.value = pairingCode.value.toUpperCase().replace(/[^23456789ABCDEFGHJKLMNPQRSTUVWXYZ]/g, "").slice(0, 12);
  connectionNotice.textContent = "Connection service is not available in this preview. No connection will be attempted.";
  connectionNotice.classList.remove("error");
});

connectButton.addEventListener("click", () => {
  const code = pairingCode.value.trim();
  if (code.length < 6) {
    connectionNotice.textContent = "Enter the complete pairing code shown in the Windows Host app.";
    connectionNotice.classList.add("error");
    pairingCode.focus();
    return;
  }

  const permission = document.querySelector('input[name="permission"]:checked')?.value || "view";
  const requestName = permission === "control" ? "remote control" : "screen viewing";
  connectionNotice.textContent = "Your " + requestName + " request is ready, but the signaling service is not implemented yet. No data was sent and no computer was accessed.";
  connectionNotice.classList.add("error");
});

if ("serviceWorker" in navigator) {
  window.addEventListener("load", () => navigator.serviceWorker.register("./sw.js").catch(() => {}));
}
