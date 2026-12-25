import { test, expect } from "@playwright/test";

test("beginner lesson: register, run, trace, grade, persist and switch theme", async ({
  page,
  request,
}) => {
  // Serverless Chromium builds can crash in native Monaco text input;
  // its supported plain-text mode exercises the exact same real API.
  // Standard Playwright Chromium in CI verifies Monaco itself.
  const plain = Boolean(process.env.CHROMIUM_PATH);
  if (plain)
    await page.addInitScript(() =>
      localStorage.setItem("xpplab-editor-mode", "plain"),
    );
  const unexpected: string[] = [];
  page.on("pageerror", (e) => unexpected.push(e.message));
  const moduleResponse = await request.get("/api/v1/modules/foundations");
  expect(moduleResponse.ok()).toBeTruthy();
  const module = await moduleResponse.json();
  const lesson = module.lessons.find(
    (l: { slug: string }) => l.slug === "first-variable",
  );
  expect(lesson).toBeTruthy();
  const lessonResponse = await request.get("/api/v1/lessons/" + lesson.id);
  const detail = await lessonResponse.json();
  const exercise = detail.exercises.find(
    (e: { slug: string }) => e.slug === "first-variable-guided",
  );
  const url = "/learn/foundations/" + lesson.id + "?exercise=" + exercise.id;

  await page.goto("/register");
  await page.getByLabel("Display name").fill("Browser learner");
  await page
    .getByLabel("Email address")
    .fill("browser-" + Date.now() + "@example.test");
  await page.getByLabel("Password", { exact: true }).fill("PwTest123!");
  await page.getByRole("button", { name: "Create account" }).click();
  await expect(page).toHaveURL(/dashboard/);

  await page.goto(url);
  await expect(
    page.getByRole("heading", { name: lesson.title, exact: true, level: 1 }),
  ).toBeVisible();
  if (plain) {
    const input = page.getByRole("textbox", { name: "X++ source editor" });
    await expect(input).toBeEditable();
    await input.evaluate((element, value) => {
      const setter = Object.getOwnPropertyDescriptor(
        HTMLTextAreaElement.prototype,
        "value",
      )?.set;
      setter?.call(element, value);
      element.dispatchEvent(new Event("input", { bubbles: true }));
    }, "int quantity = 10;\ninfo(quantity);");
    await expect(input).toHaveValue("int quantity = 10;\ninfo(quantity);");
  } else {
    const editor = page.locator(".monaco-editor textarea").first();
    await expect(editor).toBeAttached();
    await expect(
      page.getByRole("button", { name: "Run", exact: true }),
    ).toBeEnabled();
    await editor.focus();
    await page.keyboard.press("Control+a");
    await page.keyboard.insertText("int quantity = 10;\ninfo(quantity);");
  }
  await page.getByRole("button", { name: "Run", exact: true }).click();
  await expect(page.locator(".console")).toHaveText("10");
  await page.getByRole("button", { name: "Trace", exact: true }).click();
  await expect(
    page.getByText("Execution trace", { exact: true }),
  ).toBeVisible();
  await page.getByRole("button", { name: "Check code" }).click();
  await expect(page.getByText("Correct — exercise passed.")).toBeVisible();
  await page.getByRole("button", { name: "Dark theme" }).click();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "dark");
  if (process.env.XPPLAB_CAPTURE)
    await page.screenshot({
      path: process.env.XPPLAB_CAPTURE + "/lesson-dark.png",
      fullPage: true,
    });
  await page.reload();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "dark");
  await expect(page.getByText("Passed", { exact: true })).toBeVisible();
  if (plain)
    await expect(
      page.getByRole("textbox", { name: "X++ source editor" }),
    ).toHaveValue("int quantity = 10;\ninfo(quantity);");
  else await expect(page.locator(".monaco-editor")).toContainText("quantity");
  await page.getByRole("button", { name: "Light theme" }).click();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "light");
  expect(unexpected).toEqual([]);
  if (process.env.XPPLAB_CAPTURE)
    await page.screenshot({
      path: process.env.XPPLAB_CAPTURE + "/lesson-light.png",
      fullPage: true,
    });

  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole("button", { name: "Open menu" }).click();
  await expect(
    page.getByRole("navigation", { name: "Main navigation" }),
  ).toBeVisible();
  await page.getByRole("link", { name: "Reference", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "X++ reference" }),
  ).toBeVisible();
});
