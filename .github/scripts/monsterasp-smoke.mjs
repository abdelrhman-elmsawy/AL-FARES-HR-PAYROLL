import assert from "node:assert/strict";
import { chromium } from "playwright";

const frontendUrl =
  process.env.FRONTEND_URL ??
  "https://abdelrhman-elmsawy.github.io/AL-FARES-HR-PAYROLL/";
const apiBaseUrl =
  process.env.API_BASE_URL ?? "https://al-fares-hr-payroll.flyasp.net";

const browser = await chromium.launch({ headless: true });
const failures = [];

try {
  const page = await browser.newPage();
  page.setDefaultTimeout(20_000);

  page.on("pageerror", (error) => failures.push(`Frontend JavaScript error: ${error.message}`));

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
  await page.waitForFunction(
    () => {
      const root = document.querySelector("#root");
      return Boolean(root && root.childElementCount > 0);
    },
    { timeout: 30_000 },
  );

  const pageTitle = await page.title();
  console.log(`PASS frontend HTTP ${frontendResponse.status()} — title: ${pageTitle}`);

  const apiBase = apiBaseUrl.replace(/\/$/, "");
  for (const endpoint of ["/health", "/health/database"]) {
    const url = `${apiBase}${endpoint}`;
    console.log(`Checking API: ${url}`);

    const response = await page.request.get(url, { timeout: 30_000 });
    assert(
      response.ok(),
      `${endpoint} returned HTTP ${response.status()}`,
    );

    const body = await response.json();
    if (endpoint === "/health") {
      assert.equal(body.status, "ok", "API health status is not ok");
    } else {
      assert.equal(
        body.status,
        "connected",
        `Database status is ${body.status ?? "missing"}`,
      );
      assert.equal(body.provider, "PostgreSQL", "Unexpected database provider");
    }

    console.log(`PASS ${endpoint} — ${JSON.stringify(body)}`);
  }

  if (failures.length > 0) {
    throw new Error(failures.join("\n"));
  }

  console.log("PASS production smoke checks completed.");
} catch (error) {
  console.error("Production smoke checks failed:", error);
  process.exitCode = 1;
} finally {
  await browser.close();
}
