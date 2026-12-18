(() => {
  "use strict";

  const FRAME_INTERVAL_MS = 85;
  const COOLDOWN_MS = 3000;
  const RESULT_PAUSE_MS = 1200;
  const FLASH_DURATION_MS = 900;
  const ROI_SCALE = 0.75;
  const ROI_CANVAS_SIZE = 440;
  const MAX_FEED_ITEMS = 10;
  const MAX_COOLDOWN_ENTRIES = 64;
  const CAMERA_STORAGE_KEY = "cciscovery.scanner.cameraId";

  const init = () => {
    const root = document.querySelector("[data-qr-scanner]");
    if (!(root instanceof HTMLElement)) {
      return;
    }

    const stage = root.querySelector("[data-scanner-stage]");
    const video = root.querySelector("[data-scanner-video]");
    const overlay = root.querySelector("[data-scanner-overlay]");
    const overlayText = root.querySelector("[data-scanner-overlay-text]");
    const overlayStartBtn = root.querySelector("[data-scanner-overlay-start]");
    const toggleBtn = root.querySelector("[data-scanner-toggle]");
    const toggleLabel = root.querySelector("[data-scanner-toggle-label]");
    const statusBadge = root.querySelector("[data-scanner-status]");
    const switchCameraBtn = root.querySelector("[data-scanner-switch-camera]");
    const mirrorBtn = root.querySelector("[data-scanner-mirror]");
    const torchBtn = root.querySelector("[data-scanner-torch]");
    const soundBtn = root.querySelector("[data-scanner-sound]");
    const feedback = root.querySelector("[data-scanner-feedback]");
    const tokenInput = document.querySelector("[data-code-input]");

    const form = document.querySelector(".cci-scan-form");
    const summaryEl = document.querySelector("[data-scan-summary]");
    const progressEl = document.querySelector("[data-scan-progress]");
    const presentEl = document.querySelector("[data-scan-present]");
    const remainingEl = document.querySelector("[data-scan-remaining]");
    const percentEl = document.querySelector("[data-scan-percent]");
    const feedEl = document.querySelector("[data-scan-feed]");
    const feedEmptyEl = document.querySelector("[data-scan-feed-empty]");

    if (
      !(stage instanceof HTMLElement) ||
      !(video instanceof HTMLVideoElement) ||
      !(toggleBtn instanceof HTMLButtonElement) ||
      !(form instanceof HTMLFormElement)
    ) {
      return;
    }

    if (root.dataset.scannerDisabled === "true" || toggleBtn.disabled) {
      return;
    }

    const checkInUrl = root.dataset.checkinUrl || form.getAttribute("action") || "/Attendance/CheckIn";
    const eventIdInput = form.querySelector('input[name="eventId"]');
    const eventId = root.dataset.eventId || (eventIdInput instanceof HTMLInputElement ? eventIdInput.value : "");

    // Single reused offscreen canvas for Tier 2 jsQR decoding.
    const canvas = document.createElement("canvas");
    canvas.width = ROI_CANVAS_SIZE;
    canvas.height = ROI_CANVAS_SIZE;
    const ctx = canvas.getContext("2d", { willReadFrequently: true });

    let activeStream = null;
    let engine = null;
    let rafId = 0;
    let startGeneration = 0;
    let isScanning = false;
    let isStarting = false;
    let isDecoding = false;
    let isSubmitting = false;
    let lastDecodeAt = 0;
    let frameCounter = 0;
    let flashTimer = 0;
    let selectedDeviceId = "";
    try {
      selectedDeviceId = window.sessionStorage.getItem(CAMERA_STORAGE_KEY) || "";
    } catch {
      selectedDeviceId = "";
    }
    let availableCameras = [];
    let resumeScanAt = 0;
    let isMirrored = false;
    let torchEnabled = false;
    let soundEnabled = true;
    let audioCtx = null;

    const rememberCameraId = (deviceId) => {
      selectedDeviceId = deviceId || "";
      try {
        if (selectedDeviceId) {
          window.sessionStorage.setItem(CAMERA_STORAGE_KEY, selectedDeviceId);
        } else {
          window.sessionStorage.removeItem(CAMERA_STORAGE_KEY);
        }
      } catch {
        // Session storage may be unavailable in private browsing; keep the in-memory choice.
      }
    };

    const recentCodes = new Map();

    const setStatus = (label, tone) => {
      if (!(statusBadge instanceof HTMLElement)) {
        return;
      }
      statusBadge.textContent = label;
      statusBadge.dataset.tone = tone || "idle";
    };

    const setOverlay = (visible, message, showStartButton) => {
      if (overlay instanceof HTMLElement) {
        overlay.hidden = !visible;
      }
      if (overlayText instanceof HTMLElement && typeof message === "string") {
        overlayText.textContent = message;
      }
      if (overlayStartBtn instanceof HTMLButtonElement) {
        overlayStartBtn.hidden = !showStartButton;
      }
    };

    const showFeedback = (tone, headline, detail) => {
      if (!(feedback instanceof HTMLElement)) {
        return;
      }
      feedback.replaceChildren();
      feedback.classList.remove("is-success", "is-duplicate", "is-error");
      if (tone === "success" || tone === "duplicate" || tone === "error") {
        feedback.classList.add(`is-${tone}`);
      }

      const strong = document.createElement("strong");
      strong.className = "cci-qr-feedback-title";
      strong.textContent = headline;
      feedback.appendChild(strong);

      if (detail) {
        const span = document.createElement("span");
        span.className = "cci-qr-feedback-detail";
        span.textContent = detail;
        feedback.appendChild(span);
      }

      feedback.hidden = false;
    };

    const flashStage = (tone) => {
      window.clearTimeout(flashTimer);
      stage.classList.remove("is-success", "is-duplicate", "is-error");
      if (tone === "success" || tone === "duplicate" || tone === "error") {
        // Force reflow so back-to-back scans with the same tone still re-trigger the flash.
        void stage.offsetWidth;
        stage.classList.add(`is-${tone}`);
        flashTimer = window.setTimeout(() => {
          stage.classList.remove("is-success", "is-duplicate", "is-error");
        }, FLASH_DURATION_MS);
      }
    };

    const ensureAudioContext = () => {
      if (!soundEnabled) {
        return null;
      }
      const AudioCtor = window.AudioContext || window.webkitAudioContext;
      if (typeof AudioCtor !== "function") {
        return null;
      }
      try {
        if (!audioCtx) {
          audioCtx = new AudioCtor();
        }
        if (audioCtx.state === "suspended") {
          void audioCtx.resume();
        }
        return audioCtx;
      } catch {
        return null;
      }
    };

    const playChime = (tone) => {
      if (!soundEnabled) {
        return;
      }
      const ac = ensureAudioContext();
      if (!ac) {
        return;
      }
      try {
        const now = ac.currentTime;
        const playNote = (freq, startOffset, duration, type, peakGain) => {
          const osc = ac.createOscillator();
          const gain = ac.createGain();
          osc.type = type;
          osc.frequency.setValueAtTime(freq, now + startOffset);
          gain.gain.setValueAtTime(0.0001, now + startOffset);
          gain.gain.exponentialRampToValueAtTime(peakGain, now + startOffset + 0.015);
          gain.gain.exponentialRampToValueAtTime(0.0001, now + startOffset + duration);
          osc.connect(gain);
          gain.connect(ac.destination);
          osc.start(now + startOffset);
          osc.stop(now + startOffset + duration + 0.01);
        };

        if (tone === "success") {
          playNote(587.33, 0, 0.09, "sine", 0.14);
          playNote(880, 0.08, 0.14, "sine", 0.16);
        } else if (tone === "duplicate") {
          playNote(440, 0, 0.11, "sine", 0.1);
        } else {
          playNote(196, 0, 0.12, "triangle", 0.12);
          playNote(146.83, 0.11, 0.15, "triangle", 0.12);
        }
      } catch {
        // Audio feedback is optional; ignore browser audio blocks.
      }
    };

    const updateProgress = (payload) => {
      const confirmed =
        typeof payload.confirmedCount === "number" && Number.isFinite(payload.confirmedCount)
          ? payload.confirmedCount
          : null;
      const present =
        typeof payload.presentCount === "number" && Number.isFinite(payload.presentCount)
          ? payload.presentCount
          : null;
      const remaining =
        typeof payload.remainingCount === "number" && Number.isFinite(payload.remainingCount)
          ? payload.remainingCount
          : null;
      const percent =
        typeof payload.percent === "number" && Number.isFinite(payload.percent)
          ? payload.percent
          : null;

      if (confirmed === null || present === null) {
        return;
      }

      if (summaryEl instanceof HTMLElement) {
        summaryEl.textContent = `Checked in: ${present} of ${confirmed} confirmed registrations`;
      }
      if (progressEl instanceof HTMLProgressElement) {
        progressEl.max = Math.max(1, confirmed);
        progressEl.value = Math.max(0, Math.min(present, Math.max(1, confirmed)));
        if (percent !== null) {
          progressEl.textContent = `${percent}%`;
        }
      }
      if (presentEl instanceof HTMLElement) {
        presentEl.textContent = String(present);
      }
      if (remainingEl instanceof HTMLElement && remaining !== null) {
        remainingEl.textContent = String(remaining);
      }
      if (percentEl instanceof HTMLElement && percent !== null) {
        percentEl.textContent = `${percent}%`;
      }
    };

    const appendFeedItem = (tone, payload, scannedToken) => {
      if (!(feedEl instanceof HTMLElement)) {
        return;
      }

      const item = document.createElement("li");
      item.className = "cci-scan-feed-item";
      if (tone === "success" || tone === "duplicate" || tone === "error") {
        item.classList.add(`is-${tone}`);
      }

      const topRow = document.createElement("div");
      topRow.className = "cci-scan-feed-top";

      const badge = document.createElement("span");
      badge.className = "cci-scan-feed-badge";
      badge.textContent =
        tone === "success" ? "Checked in" : tone === "duplicate" ? "Already in" : "Rejected";
      topRow.appendChild(badge);

      const timeEl = document.createElement("time");
      timeEl.className = "cci-scan-feed-time";
      const nowDate = new Date();
      timeEl.dateTime = nowDate.toISOString();
      timeEl.textContent = nowDate.toLocaleTimeString([], {
        hour: "2-digit",
        minute: "2-digit",
        second: "2-digit",
      });
      topRow.appendChild(timeEl);
      item.appendChild(topRow);

      const bodyRow = document.createElement("div");
      bodyRow.className = "cci-scan-feed-body";

      const nameEl = document.createElement("span");
      nameEl.className = "cci-scan-feed-name";
      if (payload.attendeeName) {
        nameEl.textContent = payload.studentNumber
          ? `${payload.attendeeName} · ${payload.studentNumber}`
          : payload.attendeeName;
      } else {
        nameEl.textContent = payload.message || "Unrecognized ticket";
      }
      bodyRow.appendChild(nameEl);

      const codeEl = document.createElement("code");
      codeEl.className = "cci-scan-feed-code";
      const displayToken = (payload.token || scannedToken || "").trim();
      codeEl.textContent = displayToken.length > 14 ? `${displayToken.slice(0, 12)}…` : displayToken;
      bodyRow.appendChild(codeEl);

      item.appendChild(bodyRow);

      if (payload.attendeeName && payload.message) {
        const noteEl = document.createElement("p");
        noteEl.className = "cci-scan-feed-note";
        noteEl.textContent = payload.message;
        item.appendChild(noteEl);
      }

      feedEl.prepend(item);
      while (feedEl.children.length > MAX_FEED_ITEMS) {
        if (feedEl.lastElementChild) {
          feedEl.lastElementChild.remove();
        } else {
          break;
        }
      }

      feedEl.hidden = false;
      if (feedEmptyEl instanceof HTMLElement) {
        feedEmptyEl.hidden = true;
      }
    };

    const resolveEngine = async () => {
      if (
        "BarcodeDetector" in window &&
        typeof window.BarcodeDetector?.getSupportedFormats === "function"
      ) {
        try {
          const formats = await window.BarcodeDetector.getSupportedFormats();
          if (Array.isArray(formats) && formats.includes("qr_code")) {
            return {
              mode: "native",
              detector: new window.BarcodeDetector({ formats: ["qr_code"] }),
            };
          }
        } catch {
          // Fall back to jsQR below.
        }
      }

      if (typeof window.jsQR === "function") {
        return {
          mode: "jsqr",
          detector: null,
        };
      }

      return null;
    };

    const decodeWithJsQr = () => {
      if (!ctx || typeof window.jsQR !== "function") {
        return null;
      }
      const vw = video.videoWidth;
      const vh = video.videoHeight;
      if (!vw || !vh) {
        return null;
      }

      const minDim = Math.min(vw, vh);
      const roiSize = Math.max(1, Math.floor(minDim * ROI_SCALE));
      const sx = Math.floor((vw - roiSize) / 2);
      const sy = Math.floor((vh - roiSize) / 2);

      ctx.drawImage(video, sx, sy, roiSize, roiSize, 0, 0, ROI_CANVAS_SIZE, ROI_CANVAS_SIZE);
      const imageData = ctx.getImageData(0, 0, ROI_CANVAS_SIZE, ROI_CANVAS_SIZE);

      // Run faster non-inverted pass on 2 of 3 frames and attemptBoth every 3rd frame for dark-mode phone screens.
      frameCounter = (frameCounter + 1) % 3;
      const inversionAttempts = frameCounter === 0 ? "attemptBoth" : "dontInvert";
      const decoded = window.jsQR(imageData.data, ROI_CANVAS_SIZE, ROI_CANVAS_SIZE, {
        inversionAttempts,
      });

      return decoded && typeof decoded.data === "string" && decoded.data.length > 0 ? decoded.data : null;
    };

    const decodeFrame = async () => {
      if (!engine) {
        return null;
      }

      if (engine.mode === "native" && engine.detector) {
        try {
          const barcodes = await engine.detector.detect(video);
          if (Array.isArray(barcodes)) {
            for (const entry of barcodes) {
              if (entry && typeof entry.rawValue === "string" && entry.rawValue.trim().length > 0) {
                return entry.rawValue;
              }
            }
          }
          return null;
        } catch {
          if (typeof window.jsQR === "function") {
            engine = { mode: "jsqr", detector: null };
            setStatus("Live · jsQR", "live");
            return decodeWithJsQr();
          }
          return null;
        }
      }

      return decodeWithJsQr();
    };

    const pruneCooldownMap = (nowMs) => {
      if (recentCodes.size <= MAX_COOLDOWN_ENTRIES) {
        return;
      }
      for (const [key, timestamp] of recentCodes.entries()) {
        if (nowMs - timestamp >= COOLDOWN_MS) {
          recentCodes.delete(key);
        }
      }
    };

    const rejectionHeadline = (reason) => {
      switch (reason) {
        case "invalid":
          return "Invalid check-in code";
        case "wrong-event":
          return "Wrong event ticket";
        case "cancelled":
          return "Registration cancelled";
        case "unknown":
          return "Unknown check-in code";
        case "window-closed":
          return "Check-in closed";
        case "window-not-open":
          return "Check-in not open yet";
        case "manually-closed":
          return "Check-in closed by organizer";
        default:
          return "Ticket not accepted";
      }
    };

    const submitScannedToken = async (rawToken, options = {}) => {
      const isManual = options.manual === true;
      const token = rawToken.trim().toUpperCase();
      if (!token) {
        return;
      }

      const nowMs = Date.now();
      const cooldownKey = token.slice(0, 64);
      const previousScan = recentCodes.get(cooldownKey);
      // Camera scans and typed codes share the same cooldown so rapid double input cannot double-submit.
      if (previousScan !== undefined && nowMs - previousScan < COOLDOWN_MS) {
        return;
      }

      pruneCooldownMap(nowMs);
      recentCodes.set(cooldownKey, nowMs);

      if (token.length > 64) {
        flashStage("error");
        playChime("error");
        showFeedback(
          "error",
          "Invalid QR code",
          "This QR code is not a valid CCIScovery check-in ticket."
        );
        return;
      }

      const tokenField = form.querySelector('input[name="__RequestVerificationToken"]');
      const antiForgery = tokenField instanceof HTMLInputElement ? tokenField.value : "";
      if (!antiForgery) {
        flashStage("error");
        playChime("error");
        showFeedback(
          "error",
          "Security token missing",
          "Reload this page to refresh your check-in session."
        );
        return;
      }

      const body = new FormData();
      body.append("eventId", eventId);
      body.append("token", token);
      body.append("__RequestVerificationToken", antiForgery);

      isSubmitting = true;
      try {
        const response = await fetch(checkInUrl, {
          method: "POST",
          headers: {
            Accept: "application/json",
          },
          body,
          credentials: "same-origin",
        });

        if (response.status === 429) {
          flashStage("error");
          playChime("error");
          showFeedback(
            "error",
            "Too many scans",
            "Rate limit reached. Wait a few seconds before scanning the next ticket."
          );
          return;
        }

        if (response.status === 400) {
          flashStage("error");
          playChime("error");
          showFeedback(
            "error",
            "Session token expired",
            "Your check-in security token expired or is invalid. Reload the page and try again."
          );
          return;
        }

        if (response.status === 401 || response.status === 403 || response.redirected) {
          flashStage("error");
          playChime("error");
          showFeedback(
            "error",
            "Session expired",
            "Your organizer session expired. Reload the page and sign in again to continue scanning."
          );
          return;
        }

        if (!response.ok) {
          flashStage("error");
          playChime("error");
          showFeedback(
            "error",
            "Check-in request failed",
            `Server returned HTTP ${response.status}. Try again or use manual check-in below.`
          );
          return;
        }

        const contentType = (response.headers.get("content-type") || "").toLowerCase();
        if (!contentType.includes("application/json")) {
          flashStage("error");
          playChime("error");
          showFeedback(
            "error",
            "Session expired",
            "Your organizer session expired. Reload the page and sign in again to continue scanning."
          );
          return;
        }

        const payload = await response.json();
        const status =
          payload.status === "success" || payload.status === "duplicate" ? payload.status : "error";

        flashStage(status);
        playChime(status);
        updateProgress(payload);
        appendFeedItem(status, payload, token);
        resumeScanAt = Date.now() + (status === "error" ? 600 : RESULT_PAUSE_MS);

        const headline =
          status === "success"
            ? payload.attendeeName
              ? `Checked in: ${payload.attendeeName}`
              : "Attendance recorded"
            : status === "duplicate"
              ? payload.attendeeName
                ? `Already checked in: ${payload.attendeeName}`
                : "Already checked in"
              : rejectionHeadline(payload.reason);

        const detail =
          status === "error"
            ? payload.message || "This token does not match a confirmed registration for this event."
            : status === "duplicate"
              ? [
                  payload.checkedInAtLabel
                    ? `Already checked in at ${payload.checkedInAtLabel}`
                    : payload.message,
                  payload.studentNumber,
                  payload.token || token,
                ]
                  .filter(Boolean)
                  .join(" · ")
              : [payload.studentNumber, payload.token || token, payload.message].filter(Boolean).join(" · ");

        if (isManual && tokenInput instanceof HTMLInputElement) {
          if (status === "error") {
            tokenInput.select();
          } else {
            tokenInput.value = "";
            tokenInput.focus();
          }
        }

        showFeedback(status, headline, detail);
      } catch {
        resumeScanAt = Date.now() + 600;
        flashStage("error");
        playChime("error");
        showFeedback(
          "error",
          "Network error",
          "Could not reach the server. Check your connection or use manual entry below."
        );
      } finally {
        isSubmitting = false;
      }
    };

    const tick = async (timestamp) => {
      if (!isScanning) {
        return;
      }

      if (
        !document.hidden &&
        Date.now() >= resumeScanAt &&
        !isSubmitting &&
        !isDecoding &&
        video.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA &&
        video.videoWidth > 0 &&
        timestamp - lastDecodeAt >= FRAME_INTERVAL_MS
      ) {
        lastDecodeAt = timestamp;
        isDecoding = true;
        try {
          const decoded = await decodeFrame();
          if (decoded && isScanning && !isSubmitting) {
            void submitScannedToken(decoded);
          }
        } finally {
          isDecoding = false;
        }
      }

      if (isScanning) {
        rafId = window.requestAnimationFrame(tick);
      }
    };

    const syncTorchControl = () => {
      if (!(torchBtn instanceof HTMLButtonElement)) {
        return;
      }
      const track = activeStream?.getVideoTracks?.()[0];
      const caps = track && typeof track.getCapabilities === "function" ? track.getCapabilities() : null;
      const supported = Boolean(caps && caps.torch);
      torchBtn.hidden = !supported;
      if (!supported) {
        torchEnabled = false;
        torchBtn.setAttribute("aria-pressed", "false");
      }
    };

    const populateCameras = async () => {
      if (!navigator.mediaDevices?.enumerateDevices) {
        availableCameras = [];
        if (switchCameraBtn instanceof HTMLButtonElement) {
          switchCameraBtn.hidden = true;
        }
        return;
      }

      try {
        const devices = await navigator.mediaDevices.enumerateDevices();
        availableCameras = devices.filter((device) => device.kind === "videoinput");
        if (availableCameras.length <= 1) {
          availableCameras = [];
          if (switchCameraBtn instanceof HTMLButtonElement) {
            switchCameraBtn.hidden = true;
          }
          return;
        }

        const activeDeviceId =
          activeStream?.getVideoTracks?.()[0]?.getSettings?.()?.deviceId || selectedDeviceId;
        if (selectedDeviceId && !availableCameras.some((camera) => camera.deviceId === selectedDeviceId)) {
          rememberCameraId(activeDeviceId);
        } else if (!selectedDeviceId && activeDeviceId) {
          rememberCameraId(activeDeviceId);
        }

        if (switchCameraBtn instanceof HTMLButtonElement) {
          switchCameraBtn.hidden = false;
        }
      } catch {
        availableCameras = [];
        if (switchCameraBtn instanceof HTMLButtonElement) {
          switchCameraBtn.hidden = true;
        }
      }
    };

    const stopStreamTracks = (stream) => {
      if (!stream) {
        return;
      }
      stream.getTracks().forEach((track) => {
        try {
          track.stop();
        } catch {
          // Ignore errors stopping tracks.
        }
      });
    };

    const stopTracks = () => {
      stopStreamTracks(activeStream);
      activeStream = null;
      video.srcObject = null;
    };

    const stopCamera = (overlayMessage) => {
      startGeneration += 1;
      isScanning = false;
      isStarting = false;
      isDecoding = false;
      torchEnabled = false;
      if (rafId) {
        window.cancelAnimationFrame(rafId);
        rafId = 0;
      }
      stopTracks();
      video.hidden = true;
      stage.classList.remove("is-live", "is-success", "is-duplicate", "is-error");
      toggleBtn.disabled = false;
      toggleBtn.setAttribute("aria-pressed", "false");
      if (toggleLabel instanceof HTMLElement) {
        toggleLabel.textContent = "Start camera";
      }
      if (torchBtn instanceof HTMLButtonElement) {
        torchBtn.hidden = true;
        torchBtn.setAttribute("aria-pressed", "false");
      }
      setStatus("Ready", "idle");
      setOverlay(
        true,
        overlayMessage || "Point your camera at the student's QR ticket.",
        true
      );
    };

    const openMediaStream = async () => {
      const resolution = { width: { ideal: 1280 }, height: { ideal: 720 } };
      const open = (video) =>
        navigator.mediaDevices.getUserMedia({
          video,
          audio: false,
        });
      const errorName = (err) =>
        err && typeof err === "object" && "name" in err ? String(err.name) : "";
      const mustStop = (name) =>
        name === "NotAllowedError" ||
        name === "PermissionDeniedError" ||
        name === "SecurityError" ||
        name === "NotReadableError" ||
        name === "TrackStartError";

      try {
        // Prefer the rear camera as a preference, never as an exact constraint.
        return await open({
          ...(selectedDeviceId
            ? { deviceId: { exact: selectedDeviceId } }
            : { facingMode: { ideal: "environment" } }),
          ...resolution,
        });
      } catch (err) {
        const name = errorName(err);
        if (mustStop(name)) {
          throw err;
        }

        if (selectedDeviceId) {
          // The remembered device may have been unplugged; forget it and retry.
          rememberCameraId("");
          try {
            return await open({ facingMode: { ideal: "environment" }, ...resolution });
          } catch (retryErr) {
            if (mustStop(errorName(retryErr))) {
              throw retryErr;
            }
          }
        }

        try {
          return await open(true);
        } catch (fallbackErr) {
          throw fallbackErr;
        }
      }
    };

    const describeCameraError = (err) => {
      const name = err && typeof err === "object" && "name" in err ? String(err.name) : "";
      switch (name) {
        case "NotAllowedError":
        case "PermissionDeniedError":
          return "Camera permission was denied. Allow camera access in your browser settings and try again, or enter the code manually below.";
        case "NotFoundError":
        case "DevicesNotFoundError":
          return "No camera was found on this device. Connect a webcam or enter the code manually below.";
        case "NotReadableError":
        case "TrackStartError":
          return "Your camera is currently in use by another application or tab. Close it and try again.";
        default:
          return "Could not start the camera. Check permissions or use the manual code box below.";
      }
    };

    const startCamera = async () => {
      if (!window.isSecureContext) {
        const msg =
          "Camera access requires a secure HTTPS connection (or localhost). Use the manual check-in box below.";
        setStatus("HTTPS required", "error");
        setOverlay(true, msg, false);
        showFeedback("error", "Secure context required", msg);
        return;
      }

      if (!navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== "function") {
        const msg =
          "This browser does not support camera capture. Enter the 6-character code instead.";
        setStatus("Unsupported", "error");
        setOverlay(true, msg, false);
        showFeedback("error", "Camera unavailable", msg);
        return;
      }

      startGeneration += 1;
      const myGen = startGeneration;
      isScanning = false;
      isStarting = true;
      isDecoding = false;
      if (rafId) {
        window.cancelAnimationFrame(rafId);
        rafId = 0;
      }
      stopTracks();

      ensureAudioContext();
      setStatus("Starting…", "idle");
      setOverlay(true, "Requesting camera access…", false);
      toggleBtn.disabled = true;

      try {
        const resolvedEngine = await resolveEngine();
        if (myGen !== startGeneration) {
          return;
        }
        engine = resolvedEngine;
        if (!engine) {
          const msg = "QR decoder failed to load. Reload the page or enter the code manually below.";
          setStatus("Error", "error");
          setOverlay(true, msg, false);
          showFeedback("error", "Decoder unavailable", msg);
          return;
        }

        const stream = await openMediaStream();
        if (myGen !== startGeneration) {
          stopStreamTracks(stream);
          return;
        }

        activeStream = stream;
        video.srcObject = activeStream;
        video.hidden = false;
        await video.play();

        if (myGen !== startGeneration) {
          stopTracks();
          return;
        }

        const videoTrack = activeStream.getVideoTracks()[0];
        if (videoTrack) {
          const activeDeviceId = videoTrack.getSettings?.().deviceId;
          if (activeDeviceId) {
            rememberCameraId(activeDeviceId);
          }
          const boundStream = activeStream;
          videoTrack.addEventListener(
            "ended",
            () => {
              if (activeStream === boundStream && isScanning) {
                stopCamera("Camera disconnected. Start the camera again or enter the code manually below.");
                setStatus("Disconnected", "error");
                showFeedback(
                  "error",
                  "Camera disconnected",
                  "The camera stream ended unexpectedly. Reconnect your camera or enter the code manually below."
                );
              }
            },
            { once: true }
          );
        }

        isScanning = true;
        lastDecodeAt = 0;
        stage.classList.add("is-live");
        setOverlay(false, "", false);
        toggleBtn.setAttribute("aria-pressed", "true");
        if (toggleLabel instanceof HTMLElement) {
          toggleLabel.textContent = "Stop camera";
        }
        setStatus(engine.mode === "native" ? "Live · Native" : "Live · jsQR", "live");

        await populateCameras();
        if (myGen !== startGeneration) {
          return;
        }
        syncTorchControl();

        rafId = window.requestAnimationFrame(tick);
      } catch (err) {
        if (myGen !== startGeneration) {
          return;
        }
        const msg = describeCameraError(err);
        stopCamera(msg);
        setStatus("Camera blocked", "error");
        showFeedback("error", "Could not start camera", msg);
      } finally {
        if (myGen === startGeneration) {
          isStarting = false;
          toggleBtn.disabled = false;
        }
      }
    };

    toggleBtn.addEventListener("click", () => {
      if (isScanning) {
        stopCamera();
      } else {
        void startCamera();
      }
    });

    if (overlayStartBtn instanceof HTMLButtonElement) {
      overlayStartBtn.addEventListener("click", () => {
        if (!isScanning) {
          void startCamera();
        }
      });
    }

    if (switchCameraBtn instanceof HTMLButtonElement) {
      switchCameraBtn.addEventListener("click", () => {
        if (isStarting) {
          return;
        }
        if (availableCameras.length <= 1) {
          void populateCameras();
          return;
        }
        const activeDeviceId =
          activeStream?.getVideoTracks?.()[0]?.getSettings?.()?.deviceId || selectedDeviceId;
        const currentIndex = availableCameras.findIndex((camera) => camera.deviceId === activeDeviceId);
        const nextCamera =
          currentIndex >= 0
            ? availableCameras[(currentIndex + 1) % availableCameras.length]
            : availableCameras[0];
        rememberCameraId(nextCamera.deviceId);
        if (isScanning) {
          void startCamera();
        }
      });
    }

    if (mirrorBtn instanceof HTMLButtonElement) {
      mirrorBtn.addEventListener("click", () => {
        isMirrored = !isMirrored;
        video.classList.toggle("is-mirrored", isMirrored);
        mirrorBtn.setAttribute("aria-pressed", String(isMirrored));
      });
    }

    if (torchBtn instanceof HTMLButtonElement) {
      torchBtn.addEventListener("click", async () => {
        const track = activeStream?.getVideoTracks?.()[0];
        if (!track || typeof track.applyConstraints !== "function") {
          return;
        }
        const nextTorch = !torchEnabled;
        try {
          await track.applyConstraints({ advanced: [{ torch: nextTorch }] });
          torchEnabled = nextTorch;
          torchBtn.setAttribute("aria-pressed", String(torchEnabled));
        } catch {
          torchBtn.hidden = true;
        }
      });
    }

    if (soundBtn instanceof HTMLButtonElement) {
      soundBtn.addEventListener("click", () => {
        soundEnabled = !soundEnabled;
        soundBtn.setAttribute("aria-pressed", String(soundEnabled));
        const label = soundBtn.querySelector("[data-scanner-sound-label]");
        if (label instanceof HTMLElement) {
          label.textContent = soundEnabled ? "Sound on" : "Sound muted";
        }
        if (soundEnabled) {
          ensureAudioContext();
        }
      });
    }

    if (tokenInput instanceof HTMLInputElement) {
      tokenInput.addEventListener("input", () => {
        const cleaned = tokenInput.value
          .toUpperCase()
          .replace(/[^A-Z0-9]/g, "")
          .slice(0, 6);
        if (tokenInput.value !== cleaned) {
          tokenInput.value = cleaned;
        }
      });
    }

    form.addEventListener("submit", (event) => {
      event.preventDefault();
      if (isSubmitting) {
        return;
      }
      const rawCode = tokenInput instanceof HTMLInputElement ? tokenInput.value.trim().toUpperCase() : "";
      if (rawCode.length !== 6) {
        flashStage("error");
        playChime("error");
        showFeedback(
          "error",
          "Enter a 6-character code",
          "Type the 6-character code printed on the student's pass (letters and numbers only)."
        );
        if (tokenInput instanceof HTMLInputElement) {
          tokenInput.focus();
        }
        return;
      }
      void submitScannedToken(rawCode, { manual: true });
    });

    document.addEventListener("visibilitychange", () => {
      if (document.hidden && (activeStream || isScanning || isStarting)) {
        stopCamera("Camera stopped while this page was hidden. Tap Start camera to resume scanning.");
      }
    });

    window.addEventListener("pagehide", () => {
      if (activeStream || isScanning || isStarting) {
        stopCamera();
      }
    });

    window.addEventListener("beforeunload", () => {
      if (activeStream || isScanning || isStarting) {
        stopCamera();
      }
    });

    if (navigator.mediaDevices?.addEventListener) {
      navigator.mediaDevices.addEventListener("devicechange", () => {
        void populateCameras();
      });
    }
    void populateCameras();
  };

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", init);
  } else {
    init();
  }
})();
