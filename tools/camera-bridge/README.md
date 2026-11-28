# SIMULATED demo camera bridge (BR-030a) — `tools/camera-bridge/`

> **SIMULATED. Demo tool only, not a product feature and not a hardware capability.** BR-030 (no cameras)
> stays the product rule. This folder lives outside the product sources and images. Nothing in
> `start.ps1`, compose, scheduled tasks or autostart runs it, and it must be removed or disabled after the event.

The bridge runs on the **host** (it is never in a container). It reads a local webcam, runs YOLOv8n
person detection **in memory**, debounces the result to a room-level `occupied` / `vacant`, and sends
**only** `{"state": ..., "confidence": ...}` to the simulator control panel at `http://127.0.0.1:8090`
(FEAT-014, US-035). The panel publishes that room's signal through the room's existing simulated
`sim-*` device. The panel has to be in **manual mode**, and the room's card has to be switched to
**Camera (demo, BR-030a)**.

## Privacy notice (read out loud or put up a sign)

> "Camera demo: person detection in memory, nothing recorded."

BR-030a conditions this tool implements (security review SEC-FEAT-014-design-c1, SR-CAM-01…09):

1. **In memory only.** Frames live only in loop variables and are dropped every iteration. Nothing writes, encodes or uploads images. The model is called with `predict(...)` and every save/show option off. The tool never uses tracking or face/pose/re-ID models.
2. **Two fields leave the process:** `state` (`occupied`/`vacant`) and `confidence` (0–1). It sends no counts, boxes or identities, and logs only state transitions, confidence and errors.
3. **No identification, counting or tracking.** Only the `person` class is detected (`classes=[0]`).
4. **The operator starts it** explicitly, with a required `--room`. It binds one room for the whole run.
5. **One room. Stop = Unknown.** If no valid camera signal arrives for more than 15 s (or none ever arrives), the panel publishes `unknown`. Silence never means `vacant`, so no auto-release can happen on camera silence.
6. **Labelled SIMULATED.** The preview window is **off by default** (`--preview`), shows only locally, is titled "SIMULATED - demo camera (BR-030a)", and must not be projected or streamed while people other than consenting presenters are in view.
7. **Demo only.** Remove the venv and the weights after the event.

Network: the bridge only connects to `127.0.0.1:<panel port>`. Any other `--panel-url` host is refused at startup. System proxies are ignored and redirects are not followed. Before ultralytics is imported, the bridge sets `YOLO_OFFLINE=true` and `YOLO_AUTOINSTALL=false`, and it sets the ultralytics setting `sync=False` (no analytics, no runtime pip, no downloads).

## Licence note

`ultralytics` is **AGPL-3.0**. It is used here only as a separate, host-only demo tool. It is not shipped in any SpacePulse image and not linked into the product (FEAT-014 R-14-1). The `--detector hog` fallback uses only OpenCV's built-in HOG people detector (BSD/Apache).

## Model weights and token

Setup, start/stop and demo run steps are kept out of the repository (local, git-ignored documentation).

| Weights | Value |
|---|---|
| File | `tools/camera-bridge/weights/yolov8n.pt` (git-ignored) |
| Source | `https://github.com/ultralytics/assets/releases/download/v8.3.0/yolov8n.pt` |
| SHA-256 | `f59b3d833e2ff32e194b5bb8e08d211dc7c5bdf144b90d2c8412c47ccfc83b36` |

The bridge checks this hash **before** it loads the file. A missing file or a mismatch means the bridge refuses to start. It never downloads weights at runtime. (`.pt` files are serialized Python objects, so loading an untrusted one can run code.)

**Token:** the simulator's camera endpoint only works when `CAMERA_BRIDGE_TOKEN` (at least 32 random characters) is set in the git-ignored repo-root `.env`. `deploy/scripts/new-env.ps1` generates it. The bridge reads the same key from the `CAMERA_BRIDGE_TOKEN` environment variable, or else from the repo-root `.env`. It reads only that key, never prints it, and does not accept it on the command line. If the token is unset, the panel answers `503` (camera disabled).

## Files

| File | Purpose |
|---|---|
| `bridge.py` | CLI, capture loop, YOLO/HOG detectors, optional preview |
| `bridge_core.py` | Pure logic: debounce, payload, loopback URL, token, HTTP client, weights hash |
| `fetch_weights.py` | One-time download of the weights, verified against the pinned SHA-256 |
| `requirements.txt` | Exact pins for the host venv (ultralytics 8.3.41/42/45/46 are forbidden: compromised releases) |
