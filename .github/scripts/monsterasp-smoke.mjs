import assert from "node:assert/strict";
import { chromium } from "playwright";

const frontendUrl =
  process.env.FRONTEND_URL ??
  "https://abdelrhman-elmsawy.github.io/AL-FARES-HR-PAYROLL/";
const apiBaseUrl =
  process.env.API_BASE_URL ?? "https://al-fares-hr-payroll.flyasp.net";

const browser = await chromium.launch({ headless: true });
const failures = [];
const failedRequests = [];
let page;

try {
  page = await browser.newPage();
  page.setDefaultTimeout(20_000);

  page.on("pageerror", (error) => failures.push(`JavaScript: ${error.message}`));
  page.on("console", (message) => {
    if (message.type() === "error") failures.push(`Console: ${message.text()}`);
  });
  page.on("requestfailed", (request) => {
    failedRequests.push(`${request.method()} ${request.url()} — ${request.failure()?.errorText ?? "request failed"}`);
  });
  page.on("response", (response) => {
    if (response.status() >= 400) {
      const request = response.request();
      if (["script", "stylesheet", "document"].includes(request.resourceType())) {
        failures.push(`HTTP ${response.status()} loading ${request.resourceType()}: ${response.url()}`);
      }
    }
  });

  console.log(`Checking frontend: ${frontendUrl}`);
  const frontendResponse = await page.goto(frontendUrl, {
    waitUntil: "domcontentloaded",
    timeout: 45_000,
  });

  assert(frontendResponse, "Frontend navigation returned no response");
  assert(
    frontendResponse.ok(),
    `Frontend returned HTTP ${frontendResponse.status()}`,
  );

  await page.locator("#root").waitFor({ state: "attached" });
  try {
    await page.waitForFunction(() => {
      const root = document.querySelector("#root");
      return Boolean(root && root.childElementCount > 0);
    }, { timeout: 30_000 });
  } catch {
    const diagnostics = await page.evaluate(() => ({
      url: location.href,
      title: document.title,
      rootHtml: document.querySelector("#root")?.innerHTML ?? null,
      scripts: [...document.scripts].map((script) => script.src || "inline script"),
      stylesheets: [...document.querySelectorAll('link[rel="stylesheet"]')].map((link) => link.href),
      bodyText: document.body.innerText.slice(0, 1000),
    }));
    console.error("Frontend did not mount. Browser diagnostics:", JSON.stringify({
      ...diagnostics,
      pageErrors: failures,
      failedRequests,
    }, null, 2));
    await page.screenshot({ path: "playwright-frontend-failure.png", fullPage: true });
    throw new Error("React application did not render inside #root; see browser diagnostics and screenshot.");
  }

  const pageTitle = await page.title();
  console.log(`PASS frontend HTTP ${frontendResponse.status()} — title: ${pageTitle}`);

  const apiBase = apiBaseUrl.replace(/\/$/, "");

  // UI-only authentication/navigation checks. All API responses are isolated
  // in the browser; no production account or employee/payroll data is used.
  await page.route(`${apiBase}/api/**`, async (route) => {
    const request = route.request();
    const url = new URL(request.url());

    if (url.pathname === "/api/auth/login" && request.method() === "POST") {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          accessToken: "playwright-ui-only-token",
          tokenType: "Bearer",
          expiresAtUtc: "2099-01-01T00:00:00Z",
          user: {
            id: "playwright-ui-user",
            username: "playwright-ui",
            employeeId: null,
            roles: ["Manager"]
          }
        })
      });
      return;
    }

    let body = [];
    if (url.pathname === "/api/attendance/daily") body = { sessions: [] };
    if (url.pathname === "/api/settings/company-work-schedule") body = { days: [] };
    if (url.pathname === "/api/audit-logs") body = { items: [], totalCount: 0, page: 1, pageSize: 50 };
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(body)
    });
  });

  console.log("Checking login form validation and password visibility");
  const usernameInput = page.getByLabel("اسم المستخدم");
  const passwordInput = page.getByRole("textbox", { name: "كلمة المرور" });
  assert.equal(await usernameInput.getAttribute("autocomplete"), "username");
  assert.equal(await passwordInput.getAttribute("type"), "password");
  assert.equal(await usernameInput.evaluate((input) => input.validity.valueMissing), true);
  assert.equal(await passwordInput.evaluate((input) => input.validity.valueMissing), true);

  await page.getByRole("button", { name: "إظهار كلمة المرور" }).click();
  assert.equal(await passwordInput.getAttribute("type"), "text");
  await page.getByRole("button", { name: "إخفاء كلمة المرور" }).click();
  assert.equal(await passwordInput.getAttribute("type"), "password");
  console.log("PASS login required fields and password visibility");

  await usernameInput.fill("playwright-ui");
  await passwordInput.fill("ui-only-test-password");
  await page.getByRole("button", { name: "تسجيل الدخول" }).click();
  await page.getByRole("heading", { name: "أهلاً بك في نظام الفارس" }).waitFor();
  console.log("PASS login UI with isolated mocked authentication");

  for (const [label, heading] of [
    ["إدارة العاملين", "إدارة العاملين"],
    ["الحضور والانصراف", "الحضور والانصراف"],
    ["الإعدادات", "الورديات وجدول العمل"]
  ]) {
    await page.getByRole("button", { name: label, exact: true }).click();
    await page.getByRole("heading", { name: heading }).waitFor();
    console.log(`PASS navigation: ${label}`);
  }

  const apiBaseForHealth = apiBase;
  const requireSchemaCompatibility =
    process.env.REQUIRE_SCHEMA_COMPATIBILITY === "true";
  const healthEndpoints = requireSchemaCompatibility
    ? ["/health", "/health/database", "/health/schema"]
    : ["/health", "/health/database"];

  if (!requireSchemaCompatibility) {
    console.log("Skipping /health/schema on automatic push runs; use manual post-deployment verification to require schema compatibility.");
  }

  for (const endpoint of healthEndpoints) {
    const url = `${apiBaseForHealth}${endpoint}`;
    console.log(`Checking API: ${url}`);

    const response = await page.request.get(url, { timeout: 30_000 });
    assert(response.ok(), `${endpoint} returned HTTP ${response.status()}`);

    const body = await response.json();
    if (endpoint === "/health") {
      assert.equal(body.status, "ok", "API health status is not ok");
    } else if (endpoint === "/health/database") {
      assert.equal(body.status, "connected", `Database status is ${body.status ?? "missing"}`);
      assert.equal(body.provider, "PostgreSQL", "Unexpected database provider");
    } else {
      assert.equal(
        body.status,
        "compatible",
        `Database schema is ${body.status ?? "missing"}; missing: ${JSON.stringify(body.missing ?? body.missingCount ?? [])}`,
      );
      assert.equal(body.schema, "AlFares PostgreSQL upgrades 002-005");
    }

    console.log(`PASS ${endpoint} — ${JSON.stringify(body)}`);
  }

  if (failures.length > 0) throw new Error(failures.join("\n"));
  console.log("PASS production smoke checks completed.");
} catch (error) {
  console.error("Production smoke checks failed:", error);
  if (page && !failures.length && failedRequests.length) {
    console.error("Failed browser requests:", JSON.stringify(failedRequests, null, 2));
  }
  process.exitCode = 1;
} finally {
  await browser.close();
}
