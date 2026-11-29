// SIMULATED — SpacePulse demo control panel (FEAT-014). No inline script, DOM APIs + textContent only.
"use strict";

(function () {
  const POLL_MS = 1000;
  const cards = new Map();
  const statusEl = document.getElementById("status");
  const cameraStatusEl = document.getElementById("camera-status");
  const roomsEl = document.getElementById("rooms");

  function el(tag, props, children) {
    const node = document.createElement(tag);
    if (props) {
      for (const [key, value] of Object.entries(props)) {
        if (key === "text") node.textContent = value;
        else if (key === "className") node.className = value;
        else node.setAttribute(key, value);
      }
    }
    for (const child of children || []) node.appendChild(child);
    return node;
  }

  let errorUntil = 0;

  function setStatus(text, isError) {
    statusEl.textContent = text;
    statusEl.className = isError ? "status error" : "status";
    if (isError) errorUntil = Date.now() + 4000;
  }

  async function post(roomId, change) {
    try {
      const res = await fetch("/api/rooms/" + encodeURIComponent(roomId), {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(change),
        cache: "no-store",
        credentials: "omit",
      });
      if (!res.ok) setStatus("Update rejected for " + roomId + " (HTTP " + res.status + ")", true);
      await refresh();
    } catch (err) {
      setStatus("Panel not reachable: " + String(err), true);
    }
  }

  function radioGroup(roomId, field, legend, options) {
    const inputs = new Map();
    const fieldset = el("fieldset", null, [el("legend", { text: legend })]);
    for (const [value, labelText] of options) {
      const input = el("input", { type: "radio", name: roomId + "-" + field, value: value });
      input.addEventListener("change", function () {
        if (input.checked) post(roomId, { [field]: value });
      });
      inputs.set(value, input);
      fieldset.appendChild(el("label", null, [input, document.createTextNode(" " + labelText)]));
    }
    return { fieldset: fieldset, inputs: inputs };
  }

  function buildCard(room) {
    const id = room.roomId;
    const title = el("h2", null, [el("span", { text: id }), el("span", { className: "badge", text: "SIMULATED" })]);
    const device = el("div", { text: room.deviceId });
    const source = radioGroup(id, "source", "Input source", [["manual", "Manual"], ["camera", "Camera (demo, BR-030a)"]]);
    const occupancy = radioGroup(id, "occupancy", "Occupancy (manual)", [
      ["occupied", "Occupied"], ["vacant", "Vacant"], ["unknown", "Unknown"],
    ]);
    const noiseOn = el("input", { type: "checkbox" });
    noiseOn.addEventListener("change", function () { post(id, { noiseEnabled: noiseOn.checked }); });
    const slider = el("input", { type: "range", min: "20", max: "130", step: "0.5" });
    const sliderValue = el("span");
    slider.addEventListener("input", function () { sliderValue.textContent = slider.value + " dBA"; });
    slider.addEventListener("change", function () { post(id, { noiseDbA: Number(slider.value) }); });
    const noise = el("fieldset", null, [
      el("legend", { text: "Noise (relative level, not calibrated)" }),
      el("label", null, [noiseOn, document.createTextNode(" on")]),
      slider, document.createTextNode(" "), sliderValue,
    ]);
    const deviceGroup = radioGroup(id, "device", "Device", [
      ["online", "Online"], ["offline_graceful", "Offline (graceful)"], ["offline_silent", "Offline (silent)"],
    ]);
    const camera = el("div", { className: "camera" });
    const effective = el("p", { className: "effective" });
    const indicator = el("p", { className: "indicator" });
    const readout = el("pre", { className: "readout" });
    const card = el("article", { className: "card" }, [
      title, device, source.fieldset, occupancy.fieldset, camera, noise, deviceGroup.fieldset, effective, indicator, readout,
    ]);
    roomsEl.appendChild(card);
    return { source, occupancy, noiseOn, slider, sliderValue, deviceGroup, camera, effective, indicator, readout };
  }

  // FEAT-007: simulated Eco/Comfort indicator, set only by backend commands (read-only here).
  const INDICATOR_LABELS = { eco: "Eco", comfort: "Comfort" };

  function check(group, value) {
    for (const [key, input] of group.inputs) input.checked = key === value;
  }

  function fmt(value, digits) {
    return typeof value === "number" ? value.toFixed(digits) : "-";
  }

  function render(data) {
    cameraStatusEl.textContent = data.cameraEnabled
      ? "Camera endpoint enabled (demo only, BR-030a). Silence > " + data.cameraTimeoutSeconds + " s publishes Unknown."
      : "Camera disabled (CAMERA_BRIDGE_TOKEN not set).";
    for (const room of data.rooms) {
      let card = cards.get(room.roomId);
      if (!card) {
        card = buildCard(room);
        cards.set(room.roomId, card);
      }
      check(card.source, room.source);
      check(card.occupancy, room.occupancy);
      for (const input of card.occupancy.inputs.values()) input.disabled = room.source !== "manual";
      check(card.deviceGroup, room.device);
      card.noiseOn.checked = room.noiseEnabled;
      if (document.activeElement !== card.slider) {
        card.slider.value = String(room.noiseDbA);
        card.sliderValue.textContent = fmt(room.noiseDbA, 1) + " dBA";
      }
      card.slider.disabled = !room.noiseEnabled;
      if (room.source === "camera") {
        card.camera.hidden = false;
        card.camera.textContent = room.camera
          ? "Camera (demo, BR-030a): " + room.camera.state + " (" + fmt(room.camera.confidence, 2) + ") last signal " +
            room.camera.receivedAt + " (" + fmt(room.camera.ageSeconds, 0) + " s ago)"
          : "Camera (demo, BR-030a): no camera signal yet — publishing Unknown";
      } else {
        card.camera.hidden = true;
        card.camera.textContent = "";
      }
      card.effective.textContent = "Signal now: " + room.effectiveState + " (confidence " +
        fmt(room.effectiveConfidence, 2) + "), device " + room.device;
      const indicatorLabel = INDICATOR_LABELS[room.indicator] || "-";
      card.indicator.textContent = "Indicator: " + indicatorLabel + " (SIMULATED)";
      card.indicator.className = "indicator indicator-" + (INDICATOR_LABELS[room.indicator] ? room.indicator : "none");
      const last = room.last;
      card.readout.textContent = last
        ? "Last published: " + last.state + " conf " + fmt(last.confidence, 2) + ", noise " +
          (last.levelDbA === null ? "off" : fmt(last.levelDbA, 1) + " dBA") + ", seq " + last.seq + "\nat " + last.publishedAt
        : "Last published: - (waiting for broker connection)";
    }
  }

  async function refresh() {
    try {
      const res = await fetch("/api/rooms", { cache: "no-store", credentials: "omit" });
      if (!res.ok) throw new Error("HTTP " + res.status);
      render(await res.json());
      if (Date.now() >= errorUntil) setStatus("Live — updated " + new Date().toLocaleTimeString(), false);
    } catch (err) {
      setStatus("Panel not reachable: " + String(err), true);
    }
  }

  refresh();
  setInterval(refresh, POLL_MS);
})();
