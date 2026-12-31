const SESSION_KEY = "openjibo_portal_session";

const app = document.getElementById("app");

function escapeHtml(value) {
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}

function getSessionToken() {
  return localStorage.getItem(SESSION_KEY);
}

function setSessionToken(token) {
  localStorage.setItem(SESSION_KEY, token);
}

function clearSessionToken() {
  localStorage.removeItem(SESSION_KEY);
}

async function apiFetch(path, options = {}, downloadName = null) {
  const { responseType, ...requestOptions } = options;
  const token = getSessionToken();
  const headers = {
    ...(options.body ? { "Content-Type": "application/json" } : {}),
    ...(options.headers || {}),
  };

  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }

  const response = await fetch(path, {
    ...requestOptions,
    headers,
  });

  if (response.ok && downloadName) return downloadPortalFile(response, downloadName);
  if (response.ok && responseType === "blob") return response.blob();

  const payload = await response.json().catch(() => ({}));
  if (!response.ok) {
    const error = new Error(payload.error || `Request failed (${response.status})`);
    error.status = response.status;
    throw error;
  }

  return payload;
}

function formatDate(value) {
  if (!value) return "—";
  return new Date(value).toLocaleString();
}

async function renderTrustedServerDirectoryPanel() {
  try {
    const directory = await apiFetch("/api/onboarding/trusted-servers");
    const servers = directory.servers || [];
    return `
      <section class="card panel">
        <p class="eyebrow">Onboarding</p>
        <h2>Trusted server registry</h2>
        <p class="muted">This registry is backed by cloud state. It lists approved Open Jibo hosted servers that onboarding can present, while custom self-hosted entry stays separate.</p>
        <div class="meta-list compact">
          <div class="meta-item"><span>Hosted HTTPS required</span><span>${directory.hostedHttpsRequired ? "Yes" : "No"}</span></div>
          <div class="meta-item"><span>Trusted root</span><span>${escapeHtml(directory.trustedRootHost || "—")}</span></div>
          <div class="meta-item"><span>Custom entry</span><span>${directory.allowCustomEntry ? "Allowed" : "Blocked"}</span></div>
        </div>
        <div class="meta-list compact">
          <div class="meta-item"><span>Managed</span><span>Listed, public, HTTPS</span></div>
          <div class="meta-item"><span>Hybrid</span><span>Listed, cloud-synced, private</span></div>
          <div class="meta-item"><span>Self-hosted</span><span>Separate local HTTP path</span></div>
        </div>
        <p class="status info">Custom self-hosted setup uses typed host entry at onboarding. It is not part of the trusted hosted registry.</p>
        <ul class="steps">
          ${servers.map((server) => `
            <li>
              <strong>${escapeHtml(server.displayName || server.canonicalHost)}</strong>
              <span>${escapeHtml(server.canonicalHost)} · ${escapeHtml(server.serverKind || "managed")}</span>
              ${server.isTrustRoot ? `<span class="badge success">Trust root</span>` : ``}
              <div class="muted">${escapeHtml(server.description || "")}</div>
              <div class="button-row">
                ${server.isTrustRoot ? "" : `
                  <button class="button secondary trusted-server-action" data-host="${escapeHtml(server.canonicalHost)}" data-action="${server.isActive ? "revoke" : "reactivate"}" type="button">
                    ${server.isActive ? "Revoke" : "Reactivate"}
                  </button>
                  <button class="button secondary trusted-server-action" data-host="${escapeHtml(server.canonicalHost)}" data-action="mark-seen" type="button">
                    Mark seen
                  </button>
                `}
              </div>
            </li>
          `).join("")}
        </ul>
      </section>
    `;
  } catch (error) {
    return `
      <section class="card panel">
        <p class="eyebrow">Onboarding</p>
        <h2>Trusted server directory</h2>
        <p class="status error">${escapeHtml(error.message)}</p>
      </section>
    `;
  }
}

async function renderTrustedServerRegistryPanel() {
  try {
    const directory = await apiFetch("/api/onboarding/trusted-servers");
    const servers = directory.servers || [];
    return `
      <section class="card panel wide-panel">
        <div class="panel-header">
          <div>
            <p class="eyebrow">Registry</p>
            <h2>Trusted server enrollment</h2>
          </div>
          <span class="badge success">${servers.length} active</span>
        </div>
        <p class="muted">Add an Open Jibo hosted server to the trust registry. The trust root stays special, and the registry lives in persisted cloud state.</p>
        <div class="meta-list compact">
          <div class="meta-item"><span>Trusted root</span><span>${escapeHtml(directory.trustedRootHost || "api.openjibo.com")}</span></div>
          <div class="meta-item"><span>Registry source</span><span>Cloud state</span></div>
        </div>
        <div class="meta-list compact">
          <div class="meta-item"><span>Managed</span><span>Public, listed, HTTPS</span></div>
          <div class="meta-item"><span>Hybrid</span><span>Private, cloud-synced, HTTPS</span></div>
        </div>
        <ul class="steps">
          ${servers.map((server) => `
            <li>
              <strong>${escapeHtml(server.displayName || server.canonicalHost)}</strong>
              <span>${escapeHtml(server.canonicalHost)} · ${escapeHtml(server.serverKind || "managed")}</span>
              ${server.isTrustRoot ? `<span class="badge success">Trust root</span>` : ``}
              <div class="muted">
                ${server.acceptsPublicConnections ? "Public connections enabled." : "Public connections disabled."}
                ${server.participatesInCloudSync ? "Cloud sync enabled." : "Cloud sync disabled."}
              </div>
              <div class="button-row">
                ${server.isTrustRoot ? "" : `
                  <button class="button secondary trusted-server-action" data-host="${escapeHtml(server.canonicalHost)}" data-action="${server.isActive ? "revoke" : "reactivate"}" type="button">
                    ${server.isActive ? "Revoke" : "Reactivate"}
                  </button>
                  <button class="button secondary trusted-server-action" data-host="${escapeHtml(server.canonicalHost)}" data-action="mark-seen" type="button">
                    Mark seen
                  </button>
                `}
              </div>
            </li>
          `).join("")}
        </ul>
        <div class="inline-form">
          <label for="trustedServerHost">Server host</label>
          <input id="trustedServerHost" type="text" placeholder="api.example.openjibo.com">
          <label for="trustedServerName">Display name</label>
          <input id="trustedServerName" type="text" placeholder="Example hosted server">
          <label for="trustedServerKind">Server kind</label>
          <input id="trustedServerKind" type="text" value="managed">
          <label for="trustedServerReason">Reason</label>
          <input id="trustedServerReason" type="text" placeholder="Operator-approved server">
          <button class="button primary" id="addTrustedServerButton" type="button">Register trusted server</button>
        </div>
        <p id="trustedServerActionStatus" class="status hidden"></p>
      </section>
    `;
  } catch (error) {
    return `
      <section class="card panel wide-panel">
        <p class="eyebrow">Registry</p>
        <h2>Trusted server enrollment</h2>
        <p class="status error">${escapeHtml(error.message)}</p>
      </section>
    `;
  }
}

async function renderSelfHostedOnboardingPanel() {
  try {
    return `
      <section class="card panel">
        <p class="eyebrow">Onboarding</p>
        <h2>Self-hosted entry</h2>
        <p class="muted">Self-hosted runs stay out of the trusted registry. Local self-hosted mode can use HTTP. Self-hosted hybrid stays private but must use HTTPS.</p>
        <div class="meta-list compact">
          <div class="meta-item"><span>Local self-hosted</span><span>HTTP allowed, no registry</span></div>
          <div class="meta-item"><span>Self-hosted hybrid</span><span>HTTPS required, no public access</span></div>
        </div>
        <div class="inline-form">
          <label for="selfHostedMode">Mode</label>
          <input id="selfHostedMode" type="text" value="self-hosted" placeholder="self-hosted or self-hosted-hybrid">
          <label for="selfHostedHost">Host or URL</label>
          <input id="selfHostedHost" type="text" placeholder="localhost:8080 or https://server.example">
          <button class="button primary" id="validateSelfHostedButton" type="button">Validate self-hosted path</button>
        </div>
        <p id="selfHostedActionStatus" class="status hidden"></p>
      </section>
    `;
  } catch (error) {
    return `
      <section class="card panel">
        <p class="eyebrow">Onboarding</p>
        <h2>Self-hosted entry</h2>
        <p class="status error">${escapeHtml(error.message)}</p>
      </section>
    `;
  }
}

function bindPortalControls() {
  const pairButton = document.getElementById("pairButton");
  if (pairButton) {
    pairButton.addEventListener("click", async () => {
      const haCode = document.getElementById("haCode").value.trim();
      const status = document.getElementById("haActionStatus");
      try {
        await apiFetch("/api/portal/home-assistant/link", {
          method: "POST",
          body: JSON.stringify({ haCode }),
        });
        await renderDashboard("Home Assistant paired successfully.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
      }
    });
  }

  const unpairButton = document.getElementById("unpairButton");
  if (unpairButton) {
    unpairButton.addEventListener("click", async () => {
      const status = document.getElementById("haActionStatus");
      if (!window.confirm("Unpair Home Assistant from this Jibo?")) return;

      try {
        await apiFetch("/api/portal/home-assistant/link", { method: "DELETE" });
        await renderDashboard("Home Assistant unpaired.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
      }
    });
  }

  const saveHaClimateOptionsButton = document.getElementById("saveHaClimateOptionsButton");
  if (saveHaClimateOptionsButton) {
    saveHaClimateOptionsButton.addEventListener("click", async () => {
      const status = document.getElementById("haActionStatus");
      const blacklistHeat = document.getElementById("haBlacklistHeat")?.checked === true;
      const blacklistCool = document.getElementById("haBlacklistCool")?.checked === true;
      try {
        await apiFetch("/api/portal/home-assistant/climate-options", {
          method: "PUT",
          body: JSON.stringify({ blacklistHeat, blacklistCool }),
        });
        await renderDashboard("Climate options saved.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
      }
    });
  }

  const saveCalendarFeedButton = document.getElementById("saveCalendarFeedButton");
  if (saveCalendarFeedButton) {
    saveCalendarFeedButton.addEventListener("click", async () => {
      const status = document.getElementById("calendarFeedActionStatus");
      const memberId = document.getElementById("calendarMemberSelect").value;
      const icalUrl = document.getElementById("calendarIcalUrl").value.trim();
      try {
        await apiFetch(`/api/portal/calendar-feeds/${encodeURIComponent(memberId)}`, {
          method: "PUT",
          body: JSON.stringify({ icalUrl, isEnabled: true }),
        });
        document.getElementById("calendarIcalUrl").value = "";
        await renderDashboard("Calendar feed saved for that Loop member.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
        status.classList.remove("hidden");
      }
    });
  }

  const testCalendarFeedButton = document.getElementById("testCalendarFeedButton");
  if (testCalendarFeedButton) {
    testCalendarFeedButton.addEventListener("click", async () => {
      const status = document.getElementById("calendarFeedActionStatus");
      const memberId = document.getElementById("calendarMemberSelect").value;
      const icalUrl = document.getElementById("calendarIcalUrl").value.trim();
      try {
        const result = await apiFetch(`/api/portal/calendar-feeds/${encodeURIComponent(memberId)}/test`, {
          method: "POST",
          body: JSON.stringify({ icalUrl: icalUrl || undefined }),
        });
        if (!result.ok) {
          status.textContent = result.error || "Feed test failed.";
          status.className = "status error";
        } else {
          status.textContent = `Feed ok on ${result.host || "host"}. Today: ${result.todayEventCount}, tomorrow: ${result.tomorrowEventCount}.`;
          status.className = "status success";
        }
        status.classList.remove("hidden");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
        status.classList.remove("hidden");
      }
    });
  }

  const clearCalendarFeedButton = document.getElementById("clearCalendarFeedButton");
  if (clearCalendarFeedButton) {
    clearCalendarFeedButton.addEventListener("click", async () => {
      const status = document.getElementById("calendarFeedActionStatus");
      const memberId = document.getElementById("calendarMemberSelect").value;
      if (!window.confirm("Clear the saved iCal URL for this Loop member?")) return;
      try {
        await apiFetch(`/api/portal/calendar-feeds/${encodeURIComponent(memberId)}`, {
          method: "DELETE",
        });
        await renderDashboard("Calendar feed cleared for that Loop member.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
        status.classList.remove("hidden");
      }
    });
  }

  const graphDownload = document.getElementById("identityGraphDownload");
  if (graphDownload) {
    graphDownload.addEventListener("click", async () => {
      const status = document.getElementById("identityGraphActionStatus");
      status.classList.add("hidden");
      try {
        await apiFetch(graphDownload.dataset.path, {}, graphDownload.dataset.filename);
      } catch (error) {
        status.textContent = error.message;
        status.classList.remove("hidden");
      }
    });
  }

  const refreshButton = document.getElementById("refreshButton");
  if (refreshButton) {
    refreshButton.addEventListener("click", () => renderDashboard());
  }

  document.querySelectorAll(".save-member-button").forEach((button) => {
    button.addEventListener("click", async () => {
      const status = document.getElementById("loopMembersActionStatus");
      const memberId = button.getAttribute("data-member-id");
      const row = button.closest(".member-row");
      const firstName = row.querySelector(".member-first-name").value.trim();
      const lastName = row.querySelector(".member-last-name").value.trim();
      const gender = row.querySelector(".member-gender").value;

      if (!firstName) {
        status.textContent = "First name is required.";
        status.className = "status error";
        status.classList.remove("hidden");
        return;
      }

      try {
        await apiFetch(`/api/portal/loop-members/${encodeURIComponent(memberId)}`, {
          method: "PUT",
          body: JSON.stringify({ firstName, lastName, gender }),
        });
        await renderDashboard("Loop member updated.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
        status.classList.remove("hidden");
      }
    });
  });

  document.querySelectorAll(".member-photo").forEach(setupMemberPhoto);

  document.querySelectorAll(".remove-member-button").forEach((button) => {
    button.addEventListener("click", async () => {
      const status = document.getElementById("loopMembersActionStatus");
      const memberId = button.getAttribute("data-member-id");
      if (!window.confirm("Remove this person from the Loop?")) return;

      try {
        await apiFetch(`/api/portal/loop-members/${encodeURIComponent(memberId)}`, {
          method: "DELETE",
        });
        await renderDashboard("Loop member removed.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
        status.classList.remove("hidden");
      }
    });
  });

  const addMemberButton = document.getElementById("addMemberButton");
  if (addMemberButton) {
    addMemberButton.addEventListener("click", async () => {
      const status = document.getElementById("loopMembersActionStatus");
      const firstName = document.getElementById("newMemberFirstName").value.trim();
      const lastName = document.getElementById("newMemberLastName").value.trim();
      const gender = document.getElementById("newMemberGender").value;

      if (!firstName) {
        status.textContent = "First name is required.";
        status.className = "status error";
        status.classList.remove("hidden");
        return;
      }

      try {
        await apiFetch("/api/portal/loop-members", {
          method: "POST",
          body: JSON.stringify({ firstName, lastName, gender }),
        });
        await renderDashboard("Loop member added.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
        status.classList.remove("hidden");
      }
    });
  }

  document.querySelectorAll(".trusted-server-action").forEach((button) => {
    button.addEventListener("click", async () => {
      const status = document.getElementById("trustedServerActionStatus");
      const canonicalHost = button.getAttribute("data-host");
      const action = button.getAttribute("data-action");

      try {
        await apiFetch("/api/portal/trusted-servers/lifecycle", {
          method: "POST",
          body: JSON.stringify({
            canonicalHost,
            action,
          }),
        });
        await renderDashboard(`Trusted server ${action} completed.`);
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
      }
    });
  });

  const addTrustedServerButton = document.getElementById("addTrustedServerButton");
  if (addTrustedServerButton) {
    addTrustedServerButton.addEventListener("click", async () => {
      const status = document.getElementById("trustedServerActionStatus");
      const canonicalHost = document.getElementById("trustedServerHost").value.trim();
      const displayName = document.getElementById("trustedServerName").value.trim();
      const serverKind = document.getElementById("trustedServerKind").value.trim();
      const reason = document.getElementById("trustedServerReason").value.trim();

      try {
        await apiFetch("/api/portal/trusted-servers", {
          method: "POST",
          body: JSON.stringify({
            canonicalHost,
            displayName,
            serverKind,
            reason,
          }),
        });
        await renderDashboard("Trusted server registered.");
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
      }
    });
  }

  const validateSelfHostedButton = document.getElementById("validateSelfHostedButton");
  if (validateSelfHostedButton) {
    validateSelfHostedButton.addEventListener("click", async () => {
      const status = document.getElementById("selfHostedActionStatus");
      const serverMode = document.getElementById("selfHostedMode").value.trim();
      const serverHost = document.getElementById("selfHostedHost").value.trim();

      try {
        const validation = await apiFetch("/api/onboarding/self-hosted/validate", {
          method: "POST",
          body: JSON.stringify({
            serverMode,
            serverHost,
          }),
        });
        const modeLabel = validation.serverMode === "self-hosted-hybrid"
          ? "Self-hosted hybrid"
          : "Local self-hosted";
        const hostLabel = validation.canonicalHost || serverHost || "unspecified host";
        status.textContent = `${modeLabel} validated for ${hostLabel}. ${validation.trustGuidance} ${validation.requiresHttps ? "Use HTTPS." : "Use HTTP."}`;
        status.className = "status success";
      } catch (error) {
        status.textContent = error.message;
        status.className = "status error";
      }
    });
  }
}

async function renderLogin(message = "", isError = false) {
  app.innerHTML = `
    <div class="center-shell">
      <section class="card login-card">
        <p class="eyebrow">OpenJibo Portal</p>
        <h1>Sign in</h1>
        <p class="lede">Sign in with your OpenJibo account to manage your paired robots.</p>

        <label for="accountEmail">Email</label>
        <input id="accountEmail" type="email" autocomplete="email" placeholder="ChunkyLover53@aol.com">

        <label for="accountPassword">Password</label>
        <input id="accountPassword" type="password" autocomplete="current-password" minlength="8" maxlength="32">

        <div class="button-row">
          <button class="button primary" id="loginButton" type="button">Sign in</button>
        </div>
        <div class="button-row">
          <button class="button secondary" id="createAccountButton" type="button">Create an Account</button>
          <button class="button secondary" id="legacyCodeButton" type="button">Legacy Code Login</button>
        </div>

        ${message ? `<p class="status ${isError ? "error" : "success"}">${escapeHtml(message)}</p>` : ""}
      </section>
    </div>
  `;

  const email = document.getElementById("accountEmail");
  const password = document.getElementById("accountPassword");
  const button = document.getElementById("loginButton");

  button.addEventListener("click", () => loginAccount(email.value.trim(), password.value));
  document.getElementById("createAccountButton").addEventListener("click", () => renderCreateAccount());
  document.getElementById("legacyCodeButton").addEventListener("click", () => renderLegacyCodeLogin());
  password.addEventListener("keydown", (event) => {
    if (event.key === "Enter") loginAccount(email.value.trim(), password.value);
  });
  email.focus();
  bindPortalControls();
}

async function renderCreateAccount(message = "", isError = false) {
  app.innerHTML = `
    <div class="center-shell">
      <section class="card login-card">
        <p class="eyebrow">OpenJibo Portal</p>
        <h1>Create an Account</h1>
        <p class="lede">Use 8 to 32 characters for your password.</p>

        <label for="accountEmail">Email</label>
        <input id="accountEmail" type="email" autocomplete="email" placeholder="ChunkyLover53@aol.com">
        <label for="accountPassword">Password</label>
        <input id="accountPassword" type="password" autocomplete="new-password" minlength="8" maxlength="32">
        <label for="accountPasswordConfirm">Confirm password</label>
        <input id="accountPasswordConfirm" type="password" autocomplete="new-password" minlength="8" maxlength="32">

        <div class="button-row">
          <button class="button primary" id="registerButton" type="button">Create account</button>
          <button class="button secondary" id="backToLoginButton" type="button">Back to sign in</button>
        </div>
        ${message ? `<p class="status ${isError ? "error" : "success"}">${escapeHtml(message)}</p>` : ""}
      </section>
    </div>
  `;

  const email = document.getElementById("accountEmail");
  const password = document.getElementById("accountPassword");
  const confirmation = document.getElementById("accountPasswordConfirm");
  document.getElementById("registerButton").addEventListener("click", () =>
    registerAccount(email.value.trim(), password.value, confirmation.value));
  document.getElementById("backToLoginButton").addEventListener("click", () => renderLogin());
  confirmation.addEventListener("keydown", (event) => {
    if (event.key === "Enter")
      registerAccount(email.value.trim(), password.value, confirmation.value);
  });
  email.focus();
  bindPortalControls();
}

async function renderLegacyCodeLogin(message = "", isError = false) {
  app.innerHTML = `
    <div class="center-shell">
      <section class="card login-card">
        <p class="eyebrow">OpenJibo Portal</p>
        <h1>Legacy Code Login</h1>
        <p class="lede">Say <strong>"Hey Jibo, verify me"</strong>, then enter the four-digit code Jibo speaks.</p>

        <label for="jiboCode">Verification code</label>
        <input id="jiboCode" type="text" inputmode="numeric" autocomplete="one-time-code" maxlength="8" placeholder="8042">
        <div class="button-row">
          <button class="button primary" id="legacyLoginButton" type="button">Continue to dashboard</button>
          <button class="button secondary" id="backToLoginButton" type="button">Back to sign in</button>
        </div>
        ${message ? `<p class="status ${isError ? "error" : "success"}">${escapeHtml(message)}</p>` : ""}
      </section>
    </div>
  `;

  const input = document.getElementById("jiboCode");
  document.getElementById("legacyLoginButton").addEventListener("click", () => loginLegacyCode(input.value.trim()));
  document.getElementById("backToLoginButton").addEventListener("click", () => renderLogin());
  input.addEventListener("keydown", (event) => {
    if (event.key === "Enter") loginLegacyCode(input.value.trim());
  });
  input.focus();
  bindPortalControls();
}

async function loginAccount(email, password) {
  if (!email || !password) {
    await renderLogin("Enter your email and password.", true);
    return;
  }

  try {
    const payload = await apiFetch("/api/portal/account/login", {
      method: "POST",
      body: JSON.stringify({ email, password }),
    });

    setSessionToken(payload.portalSessionToken);
    await renderAccountHome();
  } catch (error) {
    const message = error.status === 401 ? "Invalid email or password." : error.message;
    await renderLogin(message, true);
  }
}

async function registerAccount(email, password, confirmation) {
  if (!email || !password) {
    await renderCreateAccount("Enter an email and password.", true);
    return;
  }
  if (password.length < 8 || password.length > 32) {
    await renderCreateAccount("Password must be between 8 and 32 characters.", true);
    return;
  }
  if (password !== confirmation) {
    await renderCreateAccount("The passwords do not match.", true);
    return;
  }

  try {
    const payload = await apiFetch("/api/portal/account/register", {
      method: "POST",
      body: JSON.stringify({ email, password }),
    });
    setSessionToken(payload.portalSessionToken);
    await renderAccountHome();
  } catch (error) {
    await renderCreateAccount(error.message, true);
  }
}

async function loginLegacyCode(code) {
  if (!code) {
    await renderLegacyCodeLogin("Enter the verification code Jibo spoke.", true);
    return;
  }

  try {
    const payload = await apiFetch("/api/portal/jibo-verification/confirm", {
      method: "POST",
      body: JSON.stringify({ code }),
    });
    setSessionToken(payload.portalSessionToken);
    await renderDashboard();
  } catch (error) {
    await renderLegacyCodeLogin(error.message, true);
  }
}

async function renderAccountHome(message = "", isError = false) {
  const account = await apiFetch("/api/portal/account");
  const robots = account.robots || [];
  app.innerHTML = `
    <div class="center-shell">
      <section class="card login-card">
        <p class="eyebrow">OpenJibo Portal</p>
        <h1>Your Jibos</h1>
        <p class="lede">${escapeHtml(account.email)} · Select a robot or pair a new one.</p>
        ${robots.length ? `
          <div>
            ${robots.map(robot => `
              <div class="robot-name-row">
                <div class="robot-name-identity">
                  <strong>${escapeHtml(robot.friendlyName || robot.robotId)}</strong>
                  <div class="muted">${escapeHtml(robot.robotId)}</div>
                </div>
                <input class="robot-name-input" data-device-id="${escapeHtml(robot.deviceId)}"
                  value="${escapeHtml(robot.friendlyName || robot.robotId)}" maxlength="64"
                  aria-label="Name for ${escapeHtml(robot.friendlyName || robot.robotId)}">
                <div class="robot-name-actions">
                  <button class="button secondary robot-select-button" data-device-id="${escapeHtml(robot.deviceId)}" type="button">Open</button>
                  <button class="button secondary robot-name-save-button" data-device-id="${escapeHtml(robot.deviceId)}" type="button">Save name</button>
                </div>
                <label>
                  Voice style for search answers
                  <select class="robot-speech-style">
                    <option value="default">Default</option>
                    <option value="enthusiastic" ${robot.speechStyle === "enthusiastic" ? "selected" : ""}>Enthusiastic</option>
                    <option value="sheepish" ${robot.speechStyle === "sheepish" ? "selected" : ""}>Sheepish</option>
                  </select>
                </label>
                <div class="robot-name-actions">
                  <button class="button secondary robot-style-save-button" data-device-id="${escapeHtml(robot.deviceId)}" type="button">Save voice style</button>
                </div>
              </div>
            `).join("")}
          </div>
        ` : `<p class="status info">No robots are paired to this account yet.</p>`}
        <div class="loop-subsection">
          <h2>Pair a Jibo</h2>
          <p class="muted">Say <strong>"Hey Jibo, verify me"</strong> to the robot, then enter its four-digit code.</p>
          <label for="pairCode">Jibo verification code</label>
          <input id="pairCode" type="text" inputmode="numeric" autocomplete="one-time-code" maxlength="8" placeholder="8042">
          <div class="button-row">
            <button class="button primary" id="pairRobotButton" type="button">Pair Jibo</button>
            <button class="button secondary" id="accountLogoutButton" type="button">Sign out</button>
          </div>
        </div>
        ${message ? `<p class="status ${isError ? "error" : "success"}">${escapeHtml(message)}</p>` : ""}
      </section>
    </div>
  `;

  document.querySelectorAll(".robot-select-button").forEach(button => {
    button.addEventListener("click", () => selectRobot(button.dataset.deviceId));
  });
  document.querySelectorAll(".robot-name-save-button").forEach(button => {
    button.addEventListener("click", () => {
      const row = button.closest(".robot-name-row");
      const input = row.querySelector(".robot-name-input");
      saveRobotName(button.dataset.deviceId, input.value.trim());
    });
  });
  document.querySelectorAll(".robot-style-save-button").forEach(button => {
    button.addEventListener("click", () => {
      const row = button.closest(".robot-name-row");
      saveRobotSpeechStyle(button.dataset.deviceId, row.querySelector(".robot-speech-style").value);
    });
  });
  const pairCode = document.getElementById("pairCode");
  document.getElementById("pairRobotButton").addEventListener("click", () => pairRobot(pairCode.value.trim()));
  document.getElementById("accountLogoutButton").addEventListener("click", logout);
  pairCode.addEventListener("keydown", (event) => {
    if (event.key === "Enter") pairRobot(pairCode.value.trim());
  });
  pairCode.focus();
  bindPortalControls();
}

async function pairRobot(code) {
  if (!code) {
    await renderAccountHome("Enter the verification code Jibo spoke.", true);
    return;
  }
  try {
    const payload = await apiFetch("/api/portal/robots/pair", {
      method: "POST",
      body: JSON.stringify({ code }),
    });
    setSessionToken(payload.portalSessionToken);
    await renderDashboard("Jibo paired successfully.");
  } catch (error) {
    await renderAccountHome(error.message, true);
  }
}

async function selectRobot(deviceId) {
  try {
    const payload = await apiFetch("/api/portal/robots/select", {
      method: "POST",
      body: JSON.stringify({ deviceId }),
    });
    setSessionToken(payload.portalSessionToken);
    await renderDashboard();
  } catch (error) {
    await renderAccountHome(error.message, true);
  }
}

async function saveRobotName(deviceId, name) {
  if (!name) {
    await renderAccountHome("Enter a name for this robot.", true);
    return;
  }
  try {
    await apiFetch(`/api/portal/robots/${encodeURIComponent(deviceId)}/name`, {
      method: "PUT",
      body: JSON.stringify({ name }),
    });
    await renderAccountHome("Robot name saved.");
  } catch (error) {
    await renderAccountHome(error.message, true);
  }
}


async function saveRobotSpeechStyle(deviceId, style) {
  try {
    await apiFetch(`/api/portal/robots/${encodeURIComponent(deviceId)}/speech-style`, {
      method: "PUT",
      body: JSON.stringify({ style }),
    });
    await renderAccountHome("Voice style saved.");
  } catch (error) {
    await renderAccountHome(error.message, true);
  }
}

async function renderIdentityGraphPanel() {
  try {
    const graph = await apiFetch("/api/portal/identity-graph");
    const hasEvidenceBundle = Boolean(graph.evidenceBundle?.envelope);
    return `
      <section class="card panel wide-panel">
        <div class="panel-header">
          <div>
            <p class="eyebrow">Identity graph</p>
            <h2>Robot identity snapshot</h2>
          </div>
          ${hasEvidenceBundle ? '<span class="badge success">Signed evidence available</span>' : ""}
        </div>
        <div class="meta-list compact">
          <div class="meta-item"><span>Loop</span><span>${escapeHtml(graph.loopId)}</span></div>
          <div class="meta-item"><span>Robot</span><span>${escapeHtml(graph.robotId)}</span></div>
          <div class="meta-item"><span>Device</span><span>${escapeHtml(graph.deviceId)}</span></div>
          <div class="meta-item"><span>People</span><span>${graph.people?.length || 0}</span></div>
          <div class="meta-item"><span>Relationships</span><span>${graph.relationships?.length || 0}</span></div>
          <div class="meta-item"><span>Evidence signals</span><span>${graph.evidenceSignals?.length || 0}</span></div>
        </div>
        ${hasEvidenceBundle ? "" : '<p class="muted">A signed evidence bundle is unavailable for this Jibo.</p>'}
        <div class="actions-row">
          <button class="button secondary" id="identityGraphDownload" type="button"
            data-path="${hasEvidenceBundle ? "/api/portal/identity-graph/evidence-bundle" : "/api/portal/identity-graph"}"
            data-filename="${hasEvidenceBundle ? "openjibo-identity-evidence.txt" : "openjibo-identity-snapshot.json"}">
            ${hasEvidenceBundle ? "Download evidence bundle" : "Download identity snapshot"}
          </button>
        </div>
        <p id="identityGraphActionStatus" class="status error hidden" role="status"></p>
      </section>
    `;
  } catch (error) {
    return `
      <section class="card panel wide-panel">
        <p class="eyebrow">Identity graph</p>
        <h2>Robot identity snapshot</h2>
        <p class="status error">${escapeHtml(error.message)}</p>
      </section>
    `;
  }
}

function haStatusBadge(homeAssistant) {
  if (!homeAssistant?.linked) {
    return `<span class="badge neutral">Not paired</span>`;
  }

  if (homeAssistant.connected) {
    return `<span class="badge success">Connected</span>`;
  }

  return `<span class="badge warning">Linked, offline</span>`;
}

function calendarFeedStatusBadge(member) {
  if (!member?.configured) {
    return `<span class="badge neutral">Not configured</span>`;
  }
  if (!member.isEnabled) {
    return `<span class="badge warning">Disabled</span>`;
  }
  if (member.lastError) {
    return `<span class="badge warning">Needs attention</span>`;
  }
  return `<span class="badge success">Configured</span>`;
}

function genderOptionsHtml(selectedGender) {
  const gender = selectedGender || "unknown";
  const options = [
    ["unknown", "Unspecified"],
    ["male", "Male"],
    ["female", "Female"],
  ];
  return options.map(([value, label]) => `
    <option value="${value}"${gender === value ? " selected" : ""}>${label}</option>
  `).join("");
}

async function prepareProfilePhoto(file) {
  if (!file.type.match(/^image\/(jpeg|png|webp)$/) || file.size > 15 * 1024 * 1024) {
    throw new Error("Choose a JPEG, PNG, or WebP image up to 15 MB.");
  }

  let image;
  try {
    image = await createImageBitmap(file);
  } catch {
    throw new Error("This image could not be opened.");
  }

  try {
    const maxSize = 512;
    const scale = Math.min(1, maxSize / Math.max(image.width, image.height));
    const canvas = document.createElement("canvas");
    canvas.width = Math.max(1, Math.round(image.width * scale));
    canvas.height = Math.max(1, Math.round(image.height * scale));
    const context = canvas.getContext("2d", { alpha: false });
    context.fillStyle = "white";
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.drawImage(image, 0, 0, canvas.width, canvas.height);
    const jpeg = await new Promise((resolve) => canvas.toBlob(resolve, "image/jpeg", 0.86));
    if (!jpeg) throw new Error("This image could not be converted to JPEG.");
    return jpeg;
  } finally {
    image.close();
  }
}

function setupMemberPhoto(control) {
  const { memberId, personName } = control.dataset;
  const path = `/api/portal/loop-members/${encodeURIComponent(memberId)}/photo`;
  const input = control.querySelector("input");
  const button = control.querySelector("button");
  const preview = control.querySelector("img");
  const status = control.querySelector(".member-photo-status");

  function showPhoto(blob) {
    const reader = new FileReader();
    reader.addEventListener("load", () => {
      preview.src = reader.result;
      preview.classList.remove("hidden");
      button.textContent = "Replace photo";
      button.setAttribute("aria-label", `Replace photo for ${personName}`);
    });
    reader.readAsDataURL(blob);
  }

  button.disabled = true;
  apiFetch(path, { responseType: "blob" }).then(showPhoto).catch((error) => {
    if (error.status !== 404) status.textContent = "Could not load profile photo.";
  }).finally(() => { button.disabled = false; });

  button.addEventListener("click", () => input.click());
  input.addEventListener("change", async () => {
    const file = input.files[0];
    input.value = "";
    if (!file) return;

    button.disabled = true;
    status.textContent = "Saving photo…";
    try {
      const photo = await prepareProfilePhoto(file);
      await apiFetch(path, { method: "PUT", headers: { "Content-Type": "image/jpeg" }, body: photo });
      showPhoto(photo);
      status.textContent = "Photo saved. It will appear after Jibo syncs the Loop.";
    } catch (error) {
      status.textContent = error.message;
    } finally {
      button.disabled = false;
    }
  });
}

function renderLoopMemberRow(member) {
  const badgeLabel = member.type === "owner" ? "Owner" : "Member";
  const badgeClass = member.type === "owner" ? "success" : "neutral";
  return `
    <div class="member-row" data-member-id="${escapeHtml(member.id)}">
      <input class="member-first-name" type="text" value="${escapeHtml(member.firstName || "")}" placeholder="First name">
      <input class="member-last-name" type="text" value="${escapeHtml(member.lastName || "")}" placeholder="Last name">
      <select class="member-gender">
        ${genderOptionsHtml(member.gender)}
      </select>
      <div class="member-row-actions">
        <span class="badge ${badgeClass}">${badgeLabel}</span>
        <button class="button secondary save-member-button" data-member-id="${escapeHtml(member.id)}" type="button">Save</button>
        ${member.canRemove ? `<button class="button danger remove-member-button" data-member-id="${escapeHtml(member.id)}" type="button">Remove</button>` : ""}
      </div>
      ${member.canUploadPhoto ? `
      <div class="member-photo" data-member-id="${escapeHtml(member.id)}" data-person-name="${escapeHtml(member.displayName)}">
        <img class="member-photo-preview hidden" alt="Profile photo for ${escapeHtml(member.displayName)}">
        <input type="file" accept="image/jpeg,image/png,image/webp" hidden>
        <button class="button secondary" type="button" aria-label="Add photo for ${escapeHtml(member.displayName)}">Add photo</button>
        <span class="muted member-photo-status" role="status"></span>
      </div>` : ""}
    </div>
  `;
}

function renderLoopMembersSection(dashboard) {
  const loopMembers = (dashboard.loopMembers && dashboard.loopMembers.members) || [];

  const memberRows = loopMembers.length === 0
    ? `<p class="muted">No people yet. Add the first person to this robot's Loop below.</p>`
    : `<div class="member-list">${loopMembers.map(renderLoopMemberRow).join("")}</div>`;

  return `
    <div class="loop-subsection">
      <div class="panel-header">
        <div>
          <h3>People</h3>
        </div>
        <span class="badge success">${loopMembers.length} ${loopMembers.length === 1 ? "person" : "people"}</span>
      </div>
      <p class="muted">Manage the household roster here. Once Jibo syncs the roster, say “Hey Jibo, meet someone new” to enroll a person's face or voice on the robot. The owner and the robot itself cannot be removed here.</p>
      ${memberRows}
      <div class="member-row member-row-add">
        <input id="newMemberFirstName" type="text" placeholder="First name">
        <input id="newMemberLastName" type="text" placeholder="Last name (optional)">
        <select id="newMemberGender">
          ${genderOptionsHtml("unknown")}
        </select>
        <button class="button primary" id="addMemberButton" type="button">Add person</button>
      </div>
      <p id="loopMembersActionStatus" class="status hidden"></p>
    </div>
  `;
}

function renderLoopPanel(dashboard) {
  const calendarFeeds = dashboard.calendarFeeds || { members: [] };
  const members = calendarFeeds.members || [];
  const options = members.map((member) => `
    <option value="${escapeHtml(member.memberId)}">
      ${escapeHtml(member.displayName || member.memberId)}
    </option>
  `).join("");

  const memberRows = members.length === 0
    ? `<li><span class="muted">No Loop people found yet. Talk to the robot once so it can sync its Loop roster, then manage calendars here.</span></li>`
    : members.map((member) => `
      <li>
        <strong>${escapeHtml(member.displayName || member.memberId)}</strong>
        ${calendarFeedStatusBadge(member)}
        <div class="muted">
          ${member.configured
            ? `Host: ${escapeHtml(member.host || "—")}${member.lastError ? ` · Last error: ${escapeHtml(member.lastError)}` : ""}`
            : "No private iCal URL saved for this person."}
        </div>
      </li>
    `).join("");

  return `
    <section class="card panel wide-panel">
      <div class="panel-header">
        <div>
          <p class="eyebrow">Household</p>
          <h2>Loop</h2>
        </div>
        <span class="badge success">${members.length} ${members.length === 1 ? "person" : "people"}</span>
      </div>
      <p class="muted">Manage this robot's Loop: add or remove people, fix a name or gender, and attach calendars.</p>

      ${renderLoopMembersSection(dashboard)}

      <div class="loop-subsection">
        <div class="panel-header">
          <div>
            <h3>Calendars</h3>
          </div>
          <span class="badge success">${members.filter((member) => member.configured).length}/${members.length} configured</span>
        </div>
        <p class="muted">Paste each Loop person's private iCal URL so personal report can read that person's calendar. The full URL is stored encrypted and is never shown again after save.</p>
        <ul class="steps">
          ${memberRows}
        </ul>
        <div class="inline-form">
          <label for="calendarMemberSelect">Person</label>
          <select id="calendarMemberSelect"${members.length === 0 ? " disabled" : ""}>
            ${options || `<option value="">No people available</option>`}
          </select>
          <label for="calendarIcalUrl">Private iCal URL</label>
          <input id="calendarIcalUrl" type="password" autocomplete="off" placeholder="https://calendar.example.com/.../basic.ics"${members.length === 0 ? " disabled" : ""}>
          <div class="button-row">
            <button class="button primary" id="saveCalendarFeedButton" type="button"${members.length === 0 ? " disabled" : ""}>Save calendar</button>
            <button class="button secondary" id="testCalendarFeedButton" type="button"${members.length === 0 ? " disabled" : ""}>Test feed</button>
            <button class="button danger" id="clearCalendarFeedButton" type="button"${members.length === 0 ? " disabled" : ""}>Clear</button>
          </div>
        </div>
        <p id="calendarFeedActionStatus" class="status hidden"></p>
      </div>
    </section>
  `;
}

function renderHomeAssistantPanel(dashboard) {
  const ha = dashboard.homeAssistant || { linked: false, connected: false };

  if (!ha.linked) {
    return `
      <section class="card panel">
        <div class="panel-header">
          <div>
            <p class="eyebrow">Integration</p>
            <h2>Home Assistant</h2>
          </div>
          ${haStatusBadge(ha)}
        </div>
        <p class="muted">Pair Home Assistant so Jibo can control devices in your home.</p>
        <ol class="steps">
          <li>Install the OpenJibo integration in Home Assistant.</li>
          <li>Set the server URL to this OpenJibo server.</li>
          <li>Copy the pairing code from the Home Assistant notification.</li>
          <li>Enter it below to link this Jibo.</li>
        </ol>
        <label for="haCode">Home Assistant pairing code</label>
        <input id="haCode" type="text" autocomplete="off" maxlength="12" placeholder="ABC123">
        <div class="button-row">
          <button class="button primary" id="pairButton" type="button">Pair Home Assistant</button>
        </div>
        <p id="haActionStatus" class="status hidden"></p>
      </section>
    `;
  }

  return `
    <section class="card panel">
      <div class="panel-header">
        <div>
          <p class="eyebrow">Integration</p>
          <h2>Home Assistant</h2>
        </div>
        ${haStatusBadge(ha)}
      </div>

      <div class="meta-list">
        <div class="meta-item"><span>Status</span><span>${ha.connected ? "Connected to server" : "Waiting for Home Assistant to connect"}</span></div>
        <div class="meta-item"><span>Paired</span><span>${formatDate(ha.pairedAtUtc)}</span></div>
        <div class="meta-item"><span>Last seen</span><span>${formatDate(ha.lastSeenUtc)}</span></div>
        <div class="meta-item"><span>Instance ID</span><span>${escapeHtml(ha.haInstanceId || "—")}</span></div>
      </div>

      <div class="climate-options" style="margin-top: 1rem;">
        <p class="eyebrow">Climate controls</p>
        <p class="muted">Choose which HVAC modes Jibo is allowed to switch to when changing temperature.</p>
        <label class="checkbox-row" style="display:flex; gap:0.5rem; align-items:center; margin:0.5rem 0;">
          <input id="haBlacklistHeat" type="checkbox" ${ha.blacklistHeat ? "checked" : ""}>
          <span>Blacklist heating (Jibo will never set heat / heat_cool)</span>
        </label>
        <label class="checkbox-row" style="display:flex; gap:0.5rem; align-items:center; margin:0.5rem 0;">
          <input id="haBlacklistCool" type="checkbox" ${ha.blacklistCool ? "checked" : ""}>
          <span>Blacklist cooling (Jibo will never set cool / heat_cool)</span>
        </label>
        <p class="muted">If both are checked, Jibo will not turn climate on from off; it can still change the setpoint.</p>
        <div class="button-row">
          <button class="button secondary" id="saveHaClimateOptionsButton" type="button">Save climate options</button>
        </div>
      </div>

      ${ha.connected ? "" : `
        <p class="status info" style="margin-top: 1rem;">
          Home Assistant is paired but not connected right now. Reload the integration or confirm the server URL in Home Assistant points to this server.
        </p>
      `}

      <div class="button-row">
        <button class="button danger" id="unpairButton" type="button">Unpair Home Assistant</button>
        <button class="button secondary" id="refreshButton" type="button">Refresh status</button>
      </div>
      <p id="haActionStatus" class="status hidden"></p>
    </section>
  `;
}

async function renderDashboard(message = "", tone = "success") {
  let dashboard;
  try {
    dashboard = await apiFetch("/api/portal/dashboard");
  } catch (error) {
    clearSessionToken();
    renderLogin(error.message, true);
    return;
  }

  const identityGraphPanel = await renderIdentityGraphPanel();

  app.innerHTML = `
    <div class="shell">
      <header class="dashboard-header">
        <div>
          <p class="eyebrow">OpenJibo Dashboard</p>
          <h1>${escapeHtml(dashboard.jiboName || dashboard.jiboFriendlyId || "Your Jibo")}</h1>
          <p class="muted">Manage integrations for this robot.</p>
        </div>
        <div class="button-row" style="margin-top: 0;">
          ${dashboard.accountUserId ? `<button class="button secondary" id="switchRobotButton" type="button">My Jibos</button>` : ""}
          <button class="button secondary" id="logoutButton" type="button">Sign out</button>
        </div>
      </header>

      <div class="grid two">
        <section class="card panel">
          <p class="eyebrow">Robot</p>
          <h2>Jibo profile</h2>
          <div class="meta-list">
            <div class="meta-item"><span>Name</span><span>${escapeHtml(dashboard.jiboName || "—")}</span></div>
            <div class="meta-item"><span>Friendly ID</span><span>${escapeHtml(dashboard.jiboFriendlyId || "—")}</span></div>
            <div class="meta-item"><span>Device ID</span><span>${escapeHtml(dashboard.jiboDeviceId || "—")}</span></div>
            <div class="meta-item"><span>Portal session</span><span>${formatDate(dashboard.sessionExpiresAtUtc)}</span></div>
          </div>
        </section>

        ${renderHomeAssistantPanel(dashboard)}
        ${renderLoopPanel(dashboard)}
      </div>

      ${identityGraphPanel}

      ${message ? `<p class="status ${tone}" style="margin-top: 1rem;">${escapeHtml(message)}</p>` : ""}
    </div>
  `;

  document.getElementById("logoutButton").addEventListener("click", logout);
  if (dashboard.accountUserId)
    document.getElementById("switchRobotButton").addEventListener("click", () => renderAccountHome());
  bindPortalControls();
}

async function logout() {
  const token = getSessionToken();
  clearSessionToken();

  if (token) {
    try {
      await apiFetch("/api/portal/logout", {
        method: "POST",
        body: JSON.stringify({ portalSessionToken: token }),
      });
    } catch {
      // Ignore logout failures once local session is cleared.
    }
  }

  await renderLogin();
}

async function bootstrap() {
  if (getSessionToken()) {
    try {
      await renderAccountHome();
      return;
    } catch (error) {
      if (error.status !== 401) {
        clearSessionToken();
        await renderLogin(error.message, true);
        return;
      }
    }
    await renderDashboard();
    return;
  }

  await renderLogin();
}

bootstrap();
