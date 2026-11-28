"""SIMULATED demo camera bridge (BR-030a) — host-only, operator-started, never part of the product.

    python tools/camera-bridge/bridge.py --room orion [--camera 0] [--preview] [--detector yolo|hog]
                                         [--panel-url http://127.0.0.1:8090]

Frames exist only in local variables of the capture loop and are dropped every iteration. Only
``{"state", "confidence"}`` leaves the process, to the panel on 127.0.0.1 (SR-CAM-04/05). The token is
read from ``CAMERA_BRIDGE_TOKEN`` (env) or the repo-root ``.env``; it is never accepted on the command
line and never printed.
"""

from __future__ import annotations

import argparse
import logging
import math
import os
import sys
import time
from typing import Any, Protocol

from bridge_core import (
    BRIDGE_DIR,
    DEFAULT_PANEL_URL,
    DETECTION_THRESHOLD,
    POST_INTERVAL_SECONDS,
    WEIGHTS_PATH,
    BridgeError,
    Debouncer,
    PanelClient,
    load_token,
    panel_endpoint,
    verify_weights,
)

log = logging.getLogger("camera_bridge")

PREVIEW_TITLE = "SIMULATED - demo camera (BR-030a)"  # ASCII: OpenCV windows/text cannot render em dashes
FRAME_PERIOD_SECONDS = 0.2  # ~5 detections per second is plenty for a room-level signal
MAX_READ_FAILURES = 50
# predict() returns candidates from this score up; the person/no-person decision uses DETECTION_THRESHOLD.
PREDICT_MIN_SCORE = 0.25
RUNS_DIR = BRIDGE_DIR / "runs"  # git-ignored; must stay empty (checked at exit)


class Detector(Protocol):
    def detect(self, frame: Any) -> tuple[float, list[tuple[int, int, int, int]]]:
        """Best person score in the frame (0.0 if none) + boxes for the optional local preview only."""
        ...


def _lock_down_ultralytics() -> None:
    """SR-CAM-05: no analytics, no runtime pip, no downloads — set before ultralytics is imported."""
    os.environ["YOLO_OFFLINE"] = "true"
    os.environ["YOLO_AUTOINSTALL"] = "false"
    os.environ["YOLO_VERBOSE"] = "false"


class YoloDetector:
    def __init__(self) -> None:
        _lock_down_ultralytics()
        weights = verify_weights(WEIGHTS_PATH)  # hash checked before the file is ever deserialised
        from ultralytics import YOLO, settings

        settings.update({"sync": False})
        self._model = YOLO(str(weights), task="detect")

    def detect(self, frame: Any) -> tuple[float, list[tuple[int, int, int, int]]]:
        # predict() only (never tracking); person class only; every output/save option off.
        # ultralytics always mkdirs an EMPTY "<project>/predict" at predictor setup, even with saving off;
        # pin it to the git-ignored tool folder (default would be <git root>/runs). Never written to.
        outputs = self._model.predict(
            frame,
            classes=[0],
            conf=PREDICT_MIN_SCORE,
            save=False,
            save_txt=False,
            save_crop=False,
            save_conf=False,
            show=False,
            verbose=False,
            stream=False,
            project=str(RUNS_DIR),
            exist_ok=True,
        )
        best = 0.0
        rects: list[tuple[int, int, int, int]] = []
        for output in outputs:
            scores = output.boxes.conf.tolist()
            coords = output.boxes.xyxy.tolist()
            for score, (x1, y1, x2, y2) in zip(scores, coords, strict=False):
                best = max(best, float(score))
                if score >= DETECTION_THRESHOLD:
                    rects.append((int(x1), int(y1), int(x2), int(y2)))
        return best, rects


class HogDetector:
    """Fallback: OpenCV's built-in HOG people detector (BSD, no download). Heuristic score mapping."""

    def __init__(self) -> None:
        import cv2

        self._cv2 = cv2
        self._hog = cv2.HOGDescriptor()
        self._hog.setSVMDetector(cv2.HOGDescriptor_getDefaultPeopleDetector())

    def detect(self, frame: Any) -> tuple[float, list[tuple[int, int, int, int]]]:
        found, weights = self._hog.detectMultiScale(frame, winStride=(8, 8), padding=(8, 8), scale=1.05)
        best = 0.0
        rects: list[tuple[int, int, int, int]] = []
        for (x, y, w, h), weight in zip(found, weights, strict=False):
            score = 1.0 / (1.0 + math.exp(-3.0 * (float(weight) - 0.5)))  # SVM margin 0.5 -> 0.5
            best = max(best, score)
            if score >= DETECTION_THRESHOLD:
                rects.append((int(x), int(y), int(x + w), int(y + h)))
        return best, rects


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        prog="bridge.py",
        description="SIMULATED demo camera bridge (BR-030a): person detection in memory -> panel signal.",
    )
    parser.add_argument("--room", required=True, help="room bound for the whole run, e.g. orion")
    parser.add_argument("--camera", type=int, default=0, choices=range(10), metavar="INDEX",
                        help="local camera index 0-9 (no URLs/files)")
    parser.add_argument("--preview", action="store_true", help="local preview window (off by default)")
    parser.add_argument("--detector", choices=("yolo", "hog"), default="yolo")
    parser.add_argument("--panel-url", default=DEFAULT_PANEL_URL, help="loopback only (default %(default)s)")
    return parser.parse_args(argv)


def _draw_preview(cv2: Any, frame: Any, rects: list[tuple[int, int, int, int]], state: str | None) -> None:
    view = frame.copy()
    for x1, y1, x2, y2 in rects:
        cv2.rectangle(view, (x1, y1), (x2, y2), (0, 200, 0), 2)
    cv2.putText(view, PREVIEW_TITLE, (10, 25), cv2.FONT_HERSHEY_SIMPLEX, 0.6, (0, 0, 255), 2)
    cv2.putText(view, f"room signal: {state or 'warming up'}", (10, 50), cv2.FONT_HERSHEY_SIMPLEX, 0.6,
                (0, 0, 255), 2)
    cv2.imshow(PREVIEW_TITLE, view)


def run(args: argparse.Namespace) -> int:
    endpoint = panel_endpoint(args.panel_url, args.room)
    client = PanelClient(endpoint, load_token())
    detector: Detector = YoloDetector() if args.detector == "yolo" else HogDetector()
    import cv2

    debouncer = Debouncer()
    log.info("SIMULATED camera bridge: room=%s camera=%s detector=%s preview=%s panel=%s",
             args.room, args.camera, args.detector, args.preview, endpoint.rsplit("/api/", 1)[0])
    log.info("Notice: camera demo - person detection in memory, nothing recorded (BR-030a)")
    cap = cv2.VideoCapture(args.camera)
    try:
        if not cap.isOpened():
            raise BridgeError(f"camera {args.camera} could not be opened")
        failures = 0
        last_post = -math.inf
        while True:
            started = time.monotonic()
            ok, frame = cap.read()
            if not ok:
                failures += 1
                if failures >= MAX_READ_FAILURES:
                    raise BridgeError("camera stopped delivering frames")
                time.sleep(FRAME_PERIOD_SECONDS)
                continue
            failures = 0
            score, rects = detector.detect(frame)
            now = time.monotonic()
            decision = debouncer.update(now, score)
            if decision.changed:
                log.info("room signal -> %s (confidence %.2f)", decision.state, decision.confidence)
            if decision.state is not None and (decision.changed or now - last_post >= POST_INTERVAL_SECONDS):
                client.post(decision.state, decision.confidence)
                last_post = now
            if args.preview:
                _draw_preview(cv2, frame, rects, decision.state)
                if cv2.waitKey(1) & 0xFF in (ord("q"), 27):
                    break
            del frame, rects
            time.sleep(max(0.0, FRAME_PERIOD_SECONDS - (time.monotonic() - started)))
    finally:
        cap.release()  # camera released on every exit path (SR-CAM-08)
        if args.preview:
            cv2.destroyAllWindows()
        log.info("camera released; the panel shows Unknown after its timeout (stop = Unknown, BR-030a(5))")
        _check_no_output_files()
    return 0


def _check_no_output_files() -> None:
    """Evidence for US-035-AC6: the ultralytics runs folder must never contain a file."""
    runs = RUNS_DIR
    files = [p for p in runs.rglob("*") if p.is_file()] if runs.is_dir() else []
    if files:
        log.error("UNEXPECTED: %d file(s) under %s - stop using the camera and report it (BR-030a)", len(files), runs)
    else:
        log.info("no output files written (checked %s)", runs)


def main(argv: list[str] | None = None) -> int:
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s %(message)s")
    args = parse_args(argv)
    try:
        return run(args)
    except KeyboardInterrupt:
        log.info("stopped by operator")
        return 0
    except BridgeError as exc:
        log.error("%s", exc)
        return 2
    except ImportError as exc:
        log.error("missing dependency (%s): install tools/camera-bridge/requirements.txt or use --detector hog",
                  exc.name)
        return 2
    except Exception as exc:  # noqa: BLE001 - no traceback/locals: frames must never reach a log (SR-CAM-04)
        log.error("camera bridge failed: %s", type(exc).__name__)
        return 1


if __name__ == "__main__":
    sys.exit(main())
