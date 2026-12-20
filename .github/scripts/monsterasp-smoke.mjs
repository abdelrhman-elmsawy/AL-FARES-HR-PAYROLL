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
  for (const endpoint of ["/health", "/health/database"]) {
    const url = `${apiBase}${endpoint}`;
    console.log(`Checking API: ${url}`);

    const response = await page.request.get(url, { timeout: 30_000 });
    assert(response.ok(), `${endpoint} returned HTTP ${response.status()}`);

    const body = await response.json();
    if (endpoint === "/health") {
      assert.equal(body.status, "ok", "API health status is not ok");
    } else {
      assert.equal(body.status, "connected", `Database status is ${body.status ?? "missing"}`);
      assert.equal(body.provider, "PostgreSQL", "Unexpected database provider");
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
