import { defineConfig } from 'vitest/config';

/**
 * Base Vitest configuration merged by the Angular CLI unit-test builder (`angular.json` → test.options.runnerConfig).
 * The builder owns include/environment/setup; only timeouts are set here.
 *
 * Why 20 s instead of Vitest's 5 s default (ITER-02-T03-c2, review finding F01):
 * the first test of every spec file pays a one-off cold start — the first TestBed navigation/render lazily
 * loads and compiles jsdom internals (CSS resolution, default stylesheet, custom-element helpers) and V8 compiles
 * the Angular runtime paths and the page's template function for the first time. Measured with an in-test CPU
 * profile: ~0.9–1.4 s at idle for RoomsPage (all later tests in the file: 80–250 ms), but 3–4.7 s in a full
 * parallel run while other builds use the CPU, i.e. right at the 5 s default. The cost is CPU-bound, not timer-
 * based (rooms-page.spec fakes Date and flushes HTTP synchronously; no real waits), so it cannot be faked away.
 * The same first-test pattern shows in every page spec (auth.guards, room-schedule-page, my-bookings-page,
 * sign-in-page: 2–4 s under load), hence a config-wide value instead of per-test overrides. No spec relies on
 * a timeout firing; 20 s only catches genuine hangs.
 */
export default defineConfig({
  test: {
    testTimeout: 20_000,
    hookTimeout: 20_000,
  },
});
