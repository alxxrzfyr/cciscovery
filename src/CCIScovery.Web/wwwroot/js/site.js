(() => {
  "use strict";

  document.addEventListener("DOMContentLoaded", () => {
  const prefersReducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  const setCollapseState = (button, target, expand) => {
    button.setAttribute("aria-expanded", String(expand));
    button.classList.toggle("collapsed", !expand);
    if (expand) {
      target.classList.remove("collapse");
      target.classList.add("collapsing");
      target.style.height = "0px";
      const finish = () => {
        target.classList.remove("collapsing");
        target.classList.add("collapse", "show");
        target.style.height = "";
      };
      if (prefersReducedMotion) {
        finish();
        return;
      }
      target.offsetHeight;
      target.style.height = `${target.scrollHeight}px`;
      window.setTimeout(finish, 350);
    } else {
      target.style.height = `${target.getBoundingClientRect().height}px`;
      target.offsetHeight;
      target.classList.add("collapsing");
      target.classList.remove("collapse", "show");
      target.style.height = "";
      const finish = () => {
        target.classList.remove("collapsing");
        target.classList.add("collapse");
      };
      if (prefersReducedMotion) {
        finish();
        return;
      }
      window.setTimeout(finish, 350);
    }
  };

  document.querySelectorAll('[data-bs-toggle="collapse"]').forEach((button) => {
    const selector = button.getAttribute("data-bs-target") || button.getAttribute("href");
    const target = selector ? document.querySelector(selector) : null;
    if (!(target instanceof HTMLElement)) {
      return;
    }

    button.addEventListener("click", (event) => {
      if (button.tagName === "A") {
        event.preventDefault();
      }
      if (target.classList.contains("collapsing")) {
        return;
      }
      setCollapseState(button, target, !target.classList.contains("show"));
    });
  });

  const mainNav = document.getElementById("mainNav");
  if (mainNav) {
    mainNav.addEventListener("click", (event) => {
      const link = event.target instanceof Element ? event.target.closest("a[href]") : null;
      if (link?.hash && link.pathname === window.location.pathname &&
          link.search === window.location.search && mainNav.classList.contains("show")) {
        const toggler = document.querySelector('[data-bs-toggle="collapse"][data-bs-target="#mainNav"]');
        if (toggler instanceof HTMLElement) {
          setCollapseState(toggler, mainNav, false);
        } else {
          mainNav.classList.remove("show");
        }
      }
    });
    document.addEventListener("keydown", (event) => {
      if (event.key === "Escape" && mainNav.classList.contains("show")) {
        const toggler = document.querySelector('[data-bs-toggle="collapse"][data-bs-target="#mainNav"]');
        if (toggler instanceof HTMLElement) {
          setCollapseState(toggler, mainNav, false);
          toggler.focus();
        } else {
          mainNav.classList.remove("show");
        }
      }
    });
  }

  document.querySelectorAll("button[data-toggle-password]").forEach((button) => {
    const targetId = button.getAttribute("aria-controls") || button.dataset.target?.replace(/^#/, "");
    const input = targetId ? document.getElementById(targetId) : null;

    if (!(input instanceof HTMLInputElement) || !["password", "text"].includes(input.type)) {
      return;
    }

    const showLabel = button.getAttribute("aria-label") || "Show password";
    const hideLabel = showLabel.replace(/^Show/i, "Hide");
    const syncButton = (visible) => {
      button.setAttribute("aria-pressed", String(visible));
      button.setAttribute("aria-label", visible ? hideLabel : showLabel);
      button.textContent = visible ? "Hide" : "Show";
    };

    syncButton(input.type === "text");
    button.addEventListener("click", (event) => {
      event.preventDefault();
      const visible = input.type === "password";
      input.type = visible ? "text" : "password";
      syncButton(visible);
    });
  });

  document.querySelectorAll("[data-password-rules]").forEach((list) => {
    const targetId = list.getAttribute("data-password-rules");
    const input = targetId ? document.getElementById(targetId) : null;
    if (!(input instanceof HTMLInputElement)) {
      return;
    }

    const checks = {
      length: (v) => v.length >= 8,
      upper: (v) => /[A-Z]/.test(v),
      lower: (v) => /[a-z]/.test(v),
      digit: (v) => /[0-9]/.test(v),
      symbol: (v) => /[^A-Za-z0-9]/.test(v),
    };

    const syncRules = () => {
      const value = input.value;
      list.querySelectorAll("[data-rule]").forEach((item) => {
        const key = item.getAttribute("data-rule");
        const met = Boolean(key && checks[key]?.(value));
        item.classList.toggle("is-met", met);
      });
    };

    input.addEventListener("input", syncRules);
    syncRules();
  });

  document.querySelectorAll("[data-password-match]").forEach((status) => {
    const passwordId = status.getAttribute("data-password-match");
    const confirmId = status.getAttribute("data-password-confirm");
    const password = passwordId ? document.getElementById(passwordId) : null;
    const confirm = confirmId ? document.getElementById(confirmId) : null;
    if (!(password instanceof HTMLInputElement) || !(confirm instanceof HTMLInputElement)) {
      return;
    }

    const syncMatch = () => {
      if (!confirm.value) {
        status.textContent = "";
        status.classList.remove("is-match", "is-mismatch");
        return;
      }

      const matches = password.value === confirm.value;
      status.textContent = matches ? "Passwords match" : "Passwords do not match yet";
      status.classList.toggle("is-match", matches);
      status.classList.toggle("is-mismatch", !matches);
    };

    password.addEventListener("input", syncMatch);
    confirm.addEventListener("input", syncMatch);
    syncMatch();
  });

  const formatStudentNumber = (input) => {
    const value = input.value;
    const selectionStart = input.selectionStart ?? value.length;
    const firstLetterIndex = value.search(/[A-Za-z]/);

    const yearChars = [];
    const seqChars = [];
    const campusChars = [];
    const suffixChars = [];

    const prefixEnd = firstLetterIndex === -1 ? value.length : firstLetterIndex;
    const prefix = value.slice(0, prefixEnd);
    const dashIndex = prefix.indexOf("-");
    const prefixDigits = [];
    for (let i = 0; i < prefixEnd; i++) {
      if (/[0-9]/.test(value[i])) {
        prefixDigits.push({ ch: value[i], idx: i });
      }
    }

    if (dashIndex !== -1) {
      const beforeDash = prefixDigits.filter((d) => d.idx < dashIndex);
      const afterDash = prefixDigits.filter((d) => d.idx > dashIndex);
      if (beforeDash.length <= 4 && afterDash.length <= 5) {
        yearChars.push(...beforeDash);
        seqChars.push(...afterDash);
      } else {
        yearChars.push(...prefixDigits.slice(0, 4));
        seqChars.push(...prefixDigits.slice(4, 9));
      }
    } else {
      yearChars.push(...prefixDigits.slice(0, 4));
      seqChars.push(...prefixDigits.slice(4, 9));
    }

    if (firstLetterIndex !== -1) {
      let collectingSuffix = false;
      for (let i = firstLetterIndex; i < value.length; i++) {
        const ch = value[i];
        if (!collectingSuffix && /[A-Za-z]/.test(ch)) {
          if (campusChars.length < 2) {
            campusChars.push({ ch: ch.toUpperCase(), idx: i });
          }
          if (campusChars.length === 2) {
            collectingSuffix = true;
          }
        } else if (/[0-9]/.test(ch)) {
          collectingSuffix = true;
          if (suffixChars.length < 1) {
            suffixChars.push({ ch, idx: i });
          }
        }
      }
    }

    const parts = [yearChars, seqChars, campusChars, suffixChars].filter((part) => part.length > 0);
    let formatted = "";
    let caret = 0;

    parts.forEach((part, partIndex) => {
      if (partIndex > 0) {
        formatted += "-";
      }
      for (const item of part) {
        formatted += item.ch;
        if (item.idx < selectionStart) {
          caret = formatted.length;
        }
      }
    });

    if (formatted !== value) {
      input.value = formatted;
      input.setSelectionRange(caret, caret);
    }
  };

  document.querySelectorAll("input[data-format-student-number]").forEach((input) => {
    if (input.selectionStart === null) {
      return;
    }

    input.addEventListener("beforeinput", (event) => {
      const caret = input.selectionStart;
      if (
        event.cancelable &&
        event.inputType === "deleteContentBackward" &&
        caret === input.selectionEnd &&
        caret > 1 &&
        input.value[caret - 1] === "-"
      ) {
        // Remove the preceding character when backspacing across a generated separator.
        event.preventDefault();
        input.setRangeText("", caret - 2, caret, "end");
        input.dispatchEvent(new InputEvent("input", { bubbles: true, inputType: event.inputType }));
      }
    });
    input.addEventListener("compositionend", () => formatStudentNumber(input));
    input.addEventListener("input", (event) => {
      if (!event.isComposing) {
        formatStudentNumber(input);
      }
    });
  });

  document.querySelectorAll("button[data-ticket-print]").forEach((button) => {
    button.hidden = false;
    button.addEventListener("click", () => window.print());
  });

  document.querySelectorAll("button[data-copy-token]").forEach((button) => {
    const token = button.dataset.copyToken;
    if (!token || !navigator.clipboard?.writeText) {
      button.hidden = true;
      return;
    }

    const defaultLabel = button.textContent?.trim() || "Copy code";
    const statusNode = button.parentElement?.querySelector("[data-copy-status]");
    let resetTimer = 0;

    button.addEventListener("click", async () => {
      try {
        await navigator.clipboard.writeText(token);
        window.clearTimeout(resetTimer);
        button.textContent = "Copied";
        button.dataset.copied = "true";
        if (statusNode) {
          statusNode.textContent = "Check-in code copied to clipboard.";
        }
        resetTimer = window.setTimeout(() => {
          button.textContent = defaultLabel;
          delete button.dataset.copied;
          if (statusNode) {
            statusNode.textContent = "";
          }
        }, 2000);
      } catch {
        if (statusNode) {
          statusNode.textContent = "Select the check-in code above to copy it manually.";
        }
      }
    });
  });

  document.querySelectorAll("form[data-organization-role]").forEach((form) => {
    const role = form.elements.namedItem("role");
    const organization = form.elements.namedItem("organizationId");
    if (!(role instanceof HTMLSelectElement) || !(organization instanceof HTMLSelectElement)) {
      return;
    }

    const syncOrganization = () => {
      const needsOrganization = role.value === form.dataset.organizationRole;
      organization.disabled = !needsOrganization;
      organization.required = needsOrganization;
      if (!needsOrganization) {
        organization.value = "";
      }
    };

    role.addEventListener("change", syncOrganization);
    syncOrganization();
  });

  const scanInput = document.querySelector("input[data-autofocus-scan]");
  if (scanInput instanceof HTMLInputElement && document.activeElement === document.body) {
    scanInput.focus({ preventScroll: true });
    if (scanInput.value) {
      scanInput.select();
    }
  }

  document.querySelectorAll("[data-retry-countdown]").forEach((node) => {
    let remaining = Number.parseInt(node.getAttribute("data-retry-countdown") || "0", 10);
    if (!Number.isFinite(remaining) || remaining <= 0) {
      return;
    }

    const unit = /\s+s\s*$/i.test(node.textContent || "") ? " s" : "s";
    node.textContent = `${remaining}${unit}`;

    const timer = window.setInterval(() => {
      remaining -= 1;
      if (remaining <= 0) {
        window.clearInterval(timer);
        node.textContent = "Ready";
        return;
      }
      node.textContent = `${remaining}${unit}`;
    }, 1000);
  });

  document.querySelectorAll("form.cci-sheet-finder").forEach((form) => {
    const dateFrom = form.querySelector("#DateFrom");
    const dateTo = form.querySelector("#DateTo");
    const dateError = form.querySelector("#discovery-date-error");
    if (
      !(dateFrom instanceof HTMLInputElement) ||
      !(dateTo instanceof HTMLInputElement) ||
      !(dateError instanceof HTMLElement)
    ) {
      return;
    }

    const syncDateRange = () => {
      const invalid = Boolean(dateFrom.value && dateTo.value && dateFrom.value > dateTo.value);
      dateFrom.toggleAttribute("aria-invalid", invalid);
      dateTo.toggleAttribute("aria-invalid", invalid);
      dateError.textContent = invalid ? "To date must be on or after the From date." : "";
      dateError.hidden = !invalid;
      return !invalid;
    };

    dateFrom.addEventListener("input", syncDateRange);
    dateTo.addEventListener("input", syncDateRange);
    form.addEventListener("submit", (event) => {
      if (!syncDateRange()) {
        event.preventDefault();
        const details = form.querySelector(".cci-sheet-filters");
        if (details instanceof HTMLDetailsElement) {
          details.open = true;
        }
        dateTo.focus({ preventScroll: true });
      }
    });
  });
});

document.addEventListener("DOMContentLoaded", () => {
  const sidebar = document.querySelector("[data-app-sidebar]");
  const toggle = document.querySelector("[data-app-nav-toggle]");
  const backdrop = document.querySelector(".cci-app-backdrop");
  const appMain = document.querySelector(".cci-app-main");
  if (!(sidebar instanceof HTMLElement) || !(toggle instanceof HTMLElement)) {
    return;
  }

  const desktopQuery = window.matchMedia("(min-width: 992px)");
  const setOpen = (open) => {
    sidebar.classList.toggle("is-open", open);
    document.body.classList.toggle("cci-nav-open", open);
    toggle.setAttribute("aria-expanded", String(open));
    if (backdrop instanceof HTMLElement) {
      backdrop.hidden = !open;
    }
    if (appMain instanceof HTMLElement) {
      appMain.inert = open && !desktopQuery.matches;
    }
    if (open) {
      const first = sidebar.querySelector("a[aria-current='page'], a[href]");
      if (first instanceof HTMLElement) {
        first.focus();
      }
    } else if (sidebar.contains(document.activeElement)) {
      toggle.focus();
    }
  };

  toggle.addEventListener("click", () => setOpen(!sidebar.classList.contains("is-open")));
  document.querySelectorAll("[data-app-nav-close]").forEach((el) => el.addEventListener("click", () => setOpen(false)));
  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && sidebar.classList.contains("is-open")) {
      setOpen(false);
    }
  });
  desktopQuery.addEventListener("change", (event) => {
    if (event.matches) {
      setOpen(false);
    }
  });
});

// App essentials: navigation progress, loading skeletons, pending submit buttons,
// toast feedback and the live poster preview. All CSP-safe (no inline script or style).
document.addEventListener("DOMContentLoaded", () => {
  const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const main = document.getElementById("main-content");

  const bar = document.createElement("div");
  bar.className = "cci-nav-progress";
  bar.setAttribute("aria-hidden", "true");
  document.body.appendChild(bar);

  let skeletonTimer = 0;
  let pendingTimer = 0;

  const clearSkeleton = () => {
    window.clearTimeout(skeletonTimer);
    if (!main) {
      return;
    }
    main.classList.remove("cci-is-navigating");
    main.removeAttribute("aria-busy");
    main.querySelectorAll(":scope > .cci-skeleton-host").forEach((node) => node.remove());
  };

  const clearPending = () => {
    document.querySelectorAll("form[data-submitting]").forEach((form) => form.removeAttribute("data-submitting"));
    document.querySelectorAll("[data-pending]").forEach((button) => {
      button.removeAttribute("data-pending");
      button.removeAttribute("aria-busy");
      button.classList.remove("is-pending");
    });
  };

  const resetNavigation = () => {
    window.clearTimeout(pendingTimer);
    bar.classList.remove("is-active");
    clearSkeleton();
    clearPending();
  };

  // A page restored from the back/forward cache must never keep a loading state.
  window.addEventListener("pageshow", resetNavigation);

  const skeletonFor = (url) => {
    if (url.origin !== window.location.origin) {
      return null;
    }
    if (/^\/Events\/Details\/\d+\/?$/i.test(url.pathname)) {
      return "cci-skeleton-details";
    }
    if (/^\/Events\/?$/i.test(url.pathname)) {
      return "cci-skeleton-list";
    }
    return null;
  };

  const startNavigation = (skeletonId) => {
    bar.classList.add("is-active");
    // Safety net: a download or a cancelled navigation never leaves the page stuck.
    window.clearTimeout(pendingTimer);
    pendingTimer = window.setTimeout(resetNavigation, 12000);

    const template = skeletonId ? document.getElementById(skeletonId) : null;
    if (!main || !(template instanceof HTMLTemplateElement)) {
      return;
    }
    window.clearTimeout(skeletonTimer);
    // A short delay keeps fast page loads from flashing a skeleton.
    skeletonTimer = window.setTimeout(() => {
      clearSkeleton();
      const host = document.createElement("div");
      host.className = "cci-skeleton-host";
      host.setAttribute("role", "status");
      host.setAttribute("aria-label", "Loading");
      host.appendChild(template.content.cloneNode(true));
      main.appendChild(host);
      main.classList.add("cci-is-navigating");
      main.setAttribute("aria-busy", "true");
      window.scrollTo({ top: 0, behavior: "auto" });
    }, 140);
  };

  document.addEventListener("click", (event) => {
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
      return;
    }
    const link = event.target instanceof Element ? event.target.closest("a[href]") : null;
    if (!(link instanceof HTMLAnchorElement)) {
      return;
    }
    const href = link.getAttribute("href") || "";
    if (href.startsWith("#") || link.hasAttribute("download") || (link.target && link.target !== "_self")) {
      return;
    }
    if (link.closest("[data-bs-toggle], [data-no-progress]")) {
      return;
    }
    const url = new URL(link.href, window.location.href);
    if (url.origin !== window.location.origin || !/^https?:$/.test(url.protocol)) {
      return;
    }
    // Same document with a different fragment: the browser only scrolls.
    if (url.pathname === window.location.pathname && url.search === window.location.search) {
      return;
    }
    startNavigation(skeletonFor(url));
  });

  document.addEventListener("submit", (event) => {
    const form = event.target;
    if (!(form instanceof HTMLFormElement)) {
      return;
    }
    if (form.hasAttribute("data-submitting")) {
      event.preventDefault();
      return;
    }
    if (event.defaultPrevented || (form.target && form.target !== "_self")) {
      return;
    }
    if (!form.noValidate && !form.checkValidity()) {
      return;
    }
    const confirmMessage = form.getAttribute("data-confirm");
    if (confirmMessage && !window.confirm(confirmMessage)) {
      event.preventDefault();
      return;
    }
    form.setAttribute("data-submitting", "");
    const submitter = event.submitter instanceof HTMLElement ? event.submitter : form.querySelector('[type="submit"]');
    if (submitter instanceof HTMLElement) {
      submitter.setAttribute("data-pending", "");
      submitter.setAttribute("aria-busy", "true");
      submitter.classList.add("is-pending");
    }
    const method = (form.getAttribute("method") || "get").toLowerCase();
    startNavigation(method === "get" ? skeletonFor(new URL(form.action || window.location.href, window.location.href)) : null);
  });

  document.querySelectorAll("[data-toast]").forEach((toast) => {
    let timer = 0;
    const close = () => {
      window.clearTimeout(timer);
      toast.classList.add("is-leaving");
      window.setTimeout(() => toast.remove(), reduceMotion ? 0 : 220);
    };
    const dismiss = toast.querySelector("[data-toast-dismiss]");
    if (dismiss) {
      dismiss.addEventListener("click", close);
    }
    toast.addEventListener("keydown", (event) => {
      if (event.key === "Escape") {
        close();
      }
    });
    let remaining = Number.parseInt(toast.getAttribute("data-toast-autodismiss") || "0", 10);
    if (!Number.isFinite(remaining) || remaining <= 0) {
      return;
    }
    let startedAt = 0;
    let isHovered = false;
    let isFocused = false;
    let isPaused = true;

    const pause = () => {
      if (isPaused) {
        return;
      }
      isPaused = true;
      window.clearTimeout(timer);
      timer = 0;
      remaining = Math.max(0, remaining - (Date.now() - startedAt));
    };

    const resume = () => {
      if (isHovered || isFocused || !isPaused) {
        return;
      }
      isPaused = false;
      window.clearTimeout(timer);
      startedAt = Date.now();
      timer = window.setTimeout(close, Math.max(remaining, 1500));
    };

    toast.addEventListener("mouseenter", () => {
      isHovered = true;
      pause();
    });
    toast.addEventListener("mouseleave", () => {
      isHovered = false;
      resume();
    });
    toast.addEventListener("focusin", () => {
      isFocused = true;
      pause();
    });
    toast.addEventListener("focusout", (event) => {
      if (!(event.relatedTarget instanceof Node) || !toast.contains(event.relatedTarget)) {
        isFocused = false;
        resume();
      }
    });
    resume();
  });

  document.querySelectorAll("[data-poster-studio]").forEach((form) => {
    const preview = form.querySelector("[data-poster-preview]");
    if (!(form instanceof HTMLFormElement) || !(preview instanceof HTMLElement)) {
      return;
    }
    const posterTitle = preview.querySelector(".cci-poster-title");
    const field = (name) => form.elements.namedItem(name);
    const set = (key, value) => {
      preview.querySelectorAll(`[data-preview="${key}"]`).forEach((node) => {
        node.textContent = value;
      });
    };
    const text = (name, fallback) => {
      const input = field(name);
      return input instanceof HTMLInputElement && input.value.trim() ? input.value.trim() : fallback;
    };
    const option = (name, fallback) => {
      const select = field(name);
      return select instanceof HTMLSelectElement && select.value ? select.options[select.selectedIndex].text : fallback;
    };
    const day = new Intl.DateTimeFormat("en-US", { weekday: "short", month: "short", day: "numeric" });
    const time = new Intl.DateTimeFormat("en-US", { hour: "numeric", minute: "2-digit" });

    const sync = () => {
      const title = text("Title", "Your event title");
      set("title", title);
      if (posterTitle) {
        posterTitle.textContent = title;
        posterTitle.classList.toggle("cci-poster-title-small", title.length > 85);
        posterTitle.classList.toggle("cci-poster-title-medium", title.length > 48 && title.length <= 85);
      }
      set("category", option("Category", "Category"));
      set("type", option("EventType", "Event type"));
      set("venue", text("Venue", "Venue"));
      const start = field("StartDateLocal");
      let schedule = "Date and time";
      if (start instanceof HTMLInputElement && start.value) {
        const date = new Date(start.value);
        if (!Number.isNaN(date.getTime())) {
          schedule = `${day.format(date)} at ${time.format(date)}`;
        }
      }
      set("schedule", schedule);
    };

    form.addEventListener("input", sync);
    form.addEventListener("change", sync);

    // Poster upload: instant local preview of a PNG, JPG or WebP file (blob: URL), drag and drop onto the frame,
    // and a quiet Remove that returns to the saved poster or the generated artwork. The server re-validates everything.
    const frame = preview.querySelector("[data-poster-frame]");
    const photo = preview.querySelector("[data-poster-photo]");
    const upload = preview.querySelector("[data-poster-upload]");
    const fileInput = preview.querySelector("[data-poster-input]");
    if (
      !(frame instanceof HTMLElement) ||
      !(photo instanceof HTMLImageElement) ||
      !(upload instanceof HTMLElement) ||
      !(fileInput instanceof HTMLInputElement)
    ) {
      return;
    }

    const removeButton = upload.querySelector("[data-poster-remove]");
    const undoButton = preview.querySelector("[data-poster-undo]");
    const removeFlag = upload.querySelector("[data-poster-remove-flag]");
    const pickLabel = upload.querySelector("[data-poster-pick-label]");
    const titleNode = upload.querySelector("[data-poster-upload-title]");
    const hintNode = upload.querySelector("[data-poster-upload-hint]");
    const dot = upload.querySelector("[data-poster-dot]");
    const message = preview.querySelector("[data-poster-message]");
    const serverError = preview.querySelector('[data-valmsg-for="PosterFile"]');
    const savedSrc = upload.dataset.savedSrc || "";
    const defaultHint = hintNode ? hintNode.textContent : "";
    const maxBytes = 5 * 1024 * 1024;
    const types = { "image/png": [".png"], "image/jpeg": [".jpg", ".jpeg"], "image/webp": [".webp"] };
    let objectUrl = "";
    let lastGoodFiles = null;

    const revoke = () => {
      if (objectUrl) {
        URL.revokeObjectURL(objectUrl);
        objectUrl = "";
      }
    };
    const say = (text, tone) => {
      if (!message) {
        return;
      }
      message.textContent = text;
      if (tone) {
        message.dataset.tone = tone;
      } else {
        delete message.dataset.tone;
      }
    };
    const clearServerError = () => {
      if (serverError) {
        serverError.textContent = "";
      }
    };
    const size = (bytes) =>
      bytes >= 1024 * 1024 ? `${(bytes / (1024 * 1024)).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;
    const removingSaved = () => removeFlag instanceof HTMLInputElement && removeFlag.value === "true";

    const render = (src, title, hint) => {
      const hasPhoto = Boolean(src);
      if (hasPhoto) {
        photo.src = src;
      } else {
        photo.removeAttribute("src");
      }
      photo.hidden = !hasPhoto;
      frame.classList.toggle("has-photo", hasPhoto);
      if (!reduceMotion) {
        frame.classList.remove("is-revealing");
        void frame.offsetWidth;
        frame.classList.add("is-revealing");
      }
      if (removeButton instanceof HTMLElement) {
        removeButton.hidden = !hasPhoto;
      }
      if (undoButton instanceof HTMLElement) {
        undoButton.hidden = !(savedSrc && removingSaved() && !hasPhoto);
      }
      if (pickLabel) {
        pickLabel.textContent = hasPhoto ? "Change poster" : "Upload poster";
      }
      if (titleNode) {
        titleNode.textContent = title;
      }
      if (hintNode) {
        hintNode.textContent = hint;
      }
      if (dot) {
        dot.classList.toggle("has-photo", hasPhoto);
      }
    };
    const renderFallback = () => {
      if (savedSrc && !removingSaved()) {
        render(savedSrc, "Custom poster", defaultHint);
      } else {
        render("", "Generated artwork", defaultHint);
      }
    };

    const problemWith = (file) => {
      const name = file.name.toLowerCase();
      const extension = name.includes(".") ? name.slice(name.lastIndexOf(".")) : "";
      const mime = (file.type || "").split(";")[0].trim().toLowerCase();
      const allowedForMime = mime ? types[mime] : null;
      const validType = mime
        ? Array.isArray(allowedForMime) && allowedForMime.includes(extension)
        : Object.values(types).some((list) => list.includes(extension));
      if (!validType) {
        return "Choose a PNG, JPG, or WebP image.";
      }
      if (file.size === 0) {
        return "That file is empty. Choose another image.";
      }
      if (file.size > maxBytes) {
        return `That image is ${size(file.size)}. Posters can be up to 5 MB.`;
      }
      return "";
    };

    const snapshotFiles = (files) => {
      if (!files || files.length === 0) {
        return null;
      }
      try {
        const transfer = new DataTransfer();
        for (const item of files) {
          transfer.items.add(item);
        }
        return transfer.files;
      } catch {
        return null;
      }
    };

    const usePoster = (file) => {
      revoke();
      objectUrl = URL.createObjectURL(file);
      if (removeFlag instanceof HTMLInputElement) {
        removeFlag.value = "false";
      }
      clearServerError();
      say("", "");
      render(objectUrl, file.name, `${size(file.size)} · ready to save`);
    };

    const restoreInput = () => {
      try {
        const restored = snapshotFiles(lastGoodFiles);
        if (restored) {
          fileInput.files = restored;
        } else {
          fileInput.value = "";
        }
      } catch {
        fileInput.value = "";
      }
    };

    if (undoButton instanceof HTMLElement) {
      undoButton.hidden = !(savedSrc && removingSaved() && photo.hidden);
    }

    fileInput.addEventListener("change", () => {
      const file = fileInput.files && fileInput.files[0];
      if (!file) {
        lastGoodFiles = null;
        revoke();
        renderFallback();
        return;
      }
      const problem = problemWith(file);
      if (problem) {
        restoreInput();
        say(problem, "error");
        return;
      }
      lastGoodFiles = snapshotFiles(fileInput.files);
      usePoster(file);
    });

    if (removeButton instanceof HTMLButtonElement) {
      removeButton.addEventListener("click", () => {
        const hadSelection = Boolean(fileInput.files && fileInput.files.length);
        fileInput.value = "";
        lastGoodFiles = null;
        revoke();
        clearServerError();
        if (hadSelection && savedSrc && !removingSaved()) {
          render(savedSrc, "Custom poster", defaultHint);
          say("", "");
        } else {
          if (savedSrc && removeFlag instanceof HTMLInputElement) {
            removeFlag.value = "true";
          }
          render("", "Generated artwork", defaultHint);
          say(savedSrc ? "The saved poster will be removed when you save." : "", "");
        }
        fileInput.focus({ preventScroll: true });
      });
    }

    if (undoButton instanceof HTMLButtonElement) {
      undoButton.addEventListener("click", () => {
        if (!savedSrc) {
          return;
        }
        fileInput.value = "";
        lastGoodFiles = null;
        revoke();
        if (removeFlag instanceof HTMLInputElement) {
          removeFlag.value = "false";
        }
        clearServerError();
        render(savedSrc, "Custom poster", defaultHint);
        say("", "");
        if (removeButton instanceof HTMLElement) {
          removeButton.focus({ preventScroll: true });
        }
      });
    }

    frame.addEventListener("click", () => fileInput.click());

    const hasFiles = (event) =>
      Boolean(event.dataTransfer && Array.from(event.dataTransfer.types || []).includes("Files"));
    ["dragenter", "dragover"].forEach((type) => {
      frame.addEventListener(type, (event) => {
        if (!hasFiles(event)) {
          return;
        }
        event.preventDefault();
        event.dataTransfer.dropEffect = "copy";
        frame.classList.add("is-dragging");
      });
    });
    ["dragleave", "dragend"].forEach((type) => {
      frame.addEventListener(type, (event) => {
        if (!(event.relatedTarget instanceof Node) || !frame.contains(event.relatedTarget)) {
          frame.classList.remove("is-dragging");
        }
      });
    });
    frame.addEventListener("drop", (event) => {
      if (!hasFiles(event)) {
        return;
      }
      event.preventDefault();
      frame.classList.remove("is-dragging");
      const file = event.dataTransfer.files[0];
      if (!file) {
        return;
      }
      const problem = problemWith(file);
      if (problem) {
        say(problem, "error");
        return;
      }
      try {
        const transfer = new DataTransfer();
        transfer.items.add(file);
        fileInput.files = transfer.files;
      } catch {
        say("Drag and drop isn't supported here. Use Upload poster instead.", "error");
        return;
      }
      lastGoodFiles = snapshotFiles(fileInput.files);
      usePoster(file);
    });

    window.addEventListener("pagehide", revoke);
  });
});

document.addEventListener("DOMContentLoaded", () => {
  const hosts = document.querySelector(".cci-campus-hosts");
  if (!hosts || !Element.prototype.animate || !window.ResizeObserver || !window.IntersectionObserver) {
    return;
  }

  const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
  const mobile = window.matchMedia("(max-width: 700px)");
  let expanded = false;
  let visible = false;

  hosts.classList.add("is-moving");

  const rows = Array.from(hosts.querySelectorAll(".cci-host-track"), (track, index) => {
    const group = track.firstElementChild;
    const copy = group.cloneNode(true);
    copy.setAttribute("aria-hidden", "true");
    copy.querySelectorAll("a").forEach((link) => {
      link.tabIndex = -1;
    });
    track.append(copy);

    let animation;
    let duration;
    let pixelsPerSecond;
    let drag;
    let hovering = false;
    const direction = index === 0 ? -1 : 1;

    function update() {
      if (!animation) {
        return;
      }
      if (expanded || !visible || hovering || drag) {
        animation.pause();
      } else {
        animation.play();
      }
    }

    function measure() {
      if (expanded) {
        return;
      }
      // One copy spans at least the viewport. Move exactly its width for a seamless loop.
      const width = group.getBoundingClientRect().width;
      if (width <= 0) {
        return;
      }
      const progress = animation && duration > 0 ? (animation.currentTime % duration) / duration : 0.18;
      pixelsPerSecond = mobile.matches ? 33 : 42;
      duration = width * 1000 / pixelsPerSecond;
      animation?.cancel();
      animation = track.animate(
        [{ transform: "translateX(0)" }, { transform: "translateX(-" + width + "px)" }],
        { duration, iterations: Infinity, direction: direction === -1 ? "normal" : "reverse" }
      );
      animation.currentTime = progress * duration;
      animation.playbackRate = 1.5;
      update();
    }

    measure();
    new ResizeObserver(measure).observe(group);
    mobile.addEventListener("change", measure);

    track.addEventListener("pointerenter", event => {
      hovering = event.pointerType === "mouse";
      update();
    });
    track.addEventListener("pointerleave", () => {
      hovering = false;
      update();
    });

    track.addEventListener("pointerdown", event => {
      if (expanded || !animation || !duration || !event.isPrimary || event.button !== 0) {
        return;
      }
      drag = { id: event.pointerId, start: event.clientX, time: animation.currentTime };
      update();
    });
    track.addEventListener("pointermove", event => {
      if (drag?.id !== event.pointerId || !animation || !duration) {
        return;
      }
      const distance = event.clientX - drag.start;
      // Leave taps on the link. Capture a swipe on the track so release cannot open it.
      if (!track.hasPointerCapture(event.pointerId)) {
        if (Math.abs(distance) < 6) {
          return;
        }
        track.setPointerCapture(event.pointerId);
      }
      const time = drag.time + direction * distance * 1000 / pixelsPerSecond;
      animation.currentTime = ((time % duration) + duration) % duration;
    });

    function finishDrag(event) {
      if (drag?.id === event.pointerId) {
        drag = null;
        update();
      }
    }
    track.addEventListener("pointerup", finishDrag);
    track.addEventListener("pointercancel", finishDrag);
    track.addEventListener("lostpointercapture", (event) => {
      // A touched link loses its implicit capture when the track takes over the swipe.
      if (event.target === track) {
        finishDrag(event);
      }
    });
    return { copy, update };
  });

  // Keep every link in view for keyboard navigation and reduced motion.
  function updateLayout() {
    expanded = reducedMotion.matches || !!hosts.querySelector(".cci-host:focus-visible");
    hosts.classList.toggle("is-moving", !expanded);
    rows.forEach((row) => {
      row.copy.hidden = expanded;
      row.update();
    });
  }

  hosts.addEventListener("focusin", (event) => {
    if (!expanded && event.target instanceof Element && event.target.matches(".cci-host:focus-visible")) {
      updateLayout();
      event.target.scrollIntoView({ block: "nearest" });
    }
  });
  hosts.addEventListener("focusout", (event) => {
    if (expanded && (!(event.relatedTarget instanceof Node) || !hosts.contains(event.relatedTarget))) {
      updateLayout();
    }
  });
  reducedMotion.addEventListener("change", updateLayout);
  new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting;
    rows.forEach((row) => row.update());
  }).observe(hosts);
  updateLayout();
});
})();

(function () {
  const body = document.body;
  if (!body || body.dataset.liveSync !== "true") {
    return;
  }

  const mode = body.dataset.liveMode || "reload";
  const initialAuth = body.dataset.liveAuth === "1";
  const initialRole = body.dataset.liveRole || "";
  const svgNs = "http://www.w3.org/2000/svg";
  let baselineVersion = null;
  let source = null;
  let reconnectTimer = null;
  let reconnectAttempts = 0;
  let versionCheckInFlight = false;
  let lastVersionCheckAt = 0;
  let reloading = false;
  let formDirty = false;
  let bannerShown = false;

  document.addEventListener("input", (event) => {
    if (event.target instanceof Element && event.target.closest("form")) {
      formDirty = true;
    }
  });

  document.addEventListener("change", (event) => {
    if (event.target instanceof Element && event.target.closest("form")) {
      formDirty = true;
    }
  });

  function isEditingForm() {
    if (mode === "notify" || formDirty) {
      return true;
    }
    if (document.querySelector("details[open], .cci-app-sidebar.is-open, .cci-notif-panel:not([hidden])")) {
      return true;
    }
    const active = document.activeElement;
    if (!(active instanceof HTMLElement)) {
      return false;
    }
    if (active.tagName === "TEXTAREA" || active.tagName === "SELECT") {
      return Boolean(active.closest("form"));
    }
    if (active.tagName === "INPUT") {
      const type = (active.getAttribute("type") || "text").toLowerCase();
      return type !== "submit" && type !== "button" && type !== "hidden" && Boolean(active.closest("form"));
    }
    return false;
  }

  function createToastIcon(pathData) {
    const svg = document.createElementNS(svgNs, "svg");
    svg.setAttribute("viewBox", "0 0 20 20");
    svg.setAttribute("aria-hidden", "true");
    svg.setAttribute("focusable", "false");
    const circle = document.createElementNS(svgNs, "circle");
    circle.setAttribute("cx", "10");
    circle.setAttribute("cy", "10");
    circle.setAttribute("r", "7.25");
    const path = document.createElementNS(svgNs, "path");
    path.setAttribute("d", pathData);
    svg.appendChild(circle);
    svg.appendChild(path);
    return svg;
  }

  function showRefreshToast() {
    if (bannerShown) {
      return;
    }
    bannerShown = true;

    let region = document.querySelector(".cci-toast-region");
    if (!region) {
      region = document.createElement("div");
      region.className = "cci-toast-region";
      const container = document.getElementById("main-content") || document.body;
      container.appendChild(region);
    }

    const toast = document.createElement("div");
    toast.className = "cci-toast cci-toast-info cci-toast-live";
    toast.setAttribute("role", "status");
    toast.setAttribute("aria-live", "polite");

    const icon = createToastIcon("M10 9v4.6M10 6.6h.01");
    icon.setAttribute("class", "cci-toast-icon");

    const text = document.createElement("p");
    text.className = "cci-toast-text";

    const refreshBtn = document.createElement("button");
    refreshBtn.type = "button";
    refreshBtn.className = "btn btn-sm btn-cci-gold";
    refreshBtn.textContent = "Refresh";
    refreshBtn.addEventListener("click", () => {
      window.location.reload();
    });

    const closeBtn = document.createElement("button");
    closeBtn.type = "button";
    closeBtn.className = "cci-toast-close";
    closeBtn.setAttribute("aria-label", "Dismiss message");
    const closeSvg = document.createElementNS(svgNs, "svg");
    closeSvg.setAttribute("viewBox", "0 0 20 20");
    closeSvg.setAttribute("aria-hidden", "true");
    closeSvg.setAttribute("focusable", "false");
    const closePath = document.createElementNS(svgNs, "path");
    closePath.setAttribute("d", "m6 6 8 8M14 6l-8 8");
    closeSvg.appendChild(closePath);
    closeBtn.appendChild(closeSvg);
    closeBtn.addEventListener("click", () => {
      toast.remove();
      bannerShown = false;
    });

    toast.appendChild(icon);
    toast.appendChild(text);
    toast.appendChild(refreshBtn);
    toast.appendChild(closeBtn);
    region.appendChild(toast);

    window.requestAnimationFrame(() => {
      text.textContent = "New updates are available.";
    });
  }

  function triggerReload() {
    if (reloading) {
      return;
    }
    reloading = true;
    disconnect();
    window.location.reload();
  }

  function handleSnapshot(snapshot) {
    if (!snapshot || typeof snapshot.version !== "number") {
      return;
    }

    const authChanged =
      Boolean(snapshot.authenticated) !== initialAuth ||
      (snapshot.role || "") !== initialRole;

    if (authChanged) {
      triggerReload();
      return;
    }

    if (baselineVersion === null) {
      baselineVersion = snapshot.version;
      return;
    }

    if (snapshot.version !== baselineVersion) {
      baselineVersion = snapshot.version;
      const willReload = !isEditingForm();
      window.dispatchEvent(
        new CustomEvent("cci:live-update", {
          detail: { version: snapshot.version, willReload },
        })
      );
      if (!willReload) {
        showRefreshToast();
      } else if (typeof window.__cciBeforeLiveReload === "function") {
        let settled = false;
        const finishReload = () => {
          if (settled) {
            return;
          }
          settled = true;
          triggerReload();
        };
        const safetyTimer = window.setTimeout(finishReload, 900);
        Promise.resolve(window.__cciBeforeLiveReload())
          .catch(() => {})
          .finally(() => {
            window.clearTimeout(safetyTimer);
            finishReload();
          });
      } else {
        triggerReload();
      }
    }
  }

  async function checkVersionNow() {
    const now = Date.now();
    if (reloading || document.hidden || versionCheckInFlight || now - lastVersionCheckAt < 500) {
      return;
    }
    versionCheckInFlight = true;
    lastVersionCheckAt = now;
    try {
      const response = await fetch("/live/version", {
        cache: "no-store",
        credentials: "same-origin",
        headers: { Accept: "application/json" },
      });
      if (!response.ok) {
        return;
      }
      const data = await response.json();
      handleSnapshot(data);
    } catch {
      // Ignore transient offline errors; reconnect handles recovery.
    } finally {
      versionCheckInFlight = false;
    }
  }

  function disconnect() {
    if (reconnectTimer) {
      window.clearTimeout(reconnectTimer);
      reconnectTimer = null;
    }
    if (source) {
      source.close();
      source = null;
    }
  }

  function connect() {
    if (
      reloading ||
      document.hidden ||
      source ||
      typeof EventSource === "undefined" ||
      navigator.onLine === false
    ) {
      return;
    }
    source = new EventSource("/live/stream");
    source.onopen = () => {
      reconnectAttempts = 0;
    };
    source.onmessage = (event) => {
      reconnectAttempts = 0;
      try {
        handleSnapshot(JSON.parse(event.data));
      } catch {
        // Ignore malformed payloads.
      }
    };
    source.onerror = () => {
      disconnect();
      if (!reloading && !document.hidden && navigator.onLine !== false) {
        const baseDelay = Math.min(30000, 3000 * Math.pow(2, reconnectAttempts));
        const jitter = Math.floor(Math.random() * 1000);
        reconnectAttempts = Math.min(reconnectAttempts + 1, 4);
        reconnectTimer = window.setTimeout(() => {
          checkVersionNow();
          connect();
        }, baseDelay + jitter);
      }
    };
  }

  window.addEventListener("online", () => {
    reconnectAttempts = 0;
    if (!document.hidden) {
      checkVersionNow();
      connect();
    }
  });

  document.addEventListener("visibilitychange", () => {
    if (document.hidden) {
      disconnect();
    } else {
      checkVersionNow();
      connect();
    }
  });

  window.addEventListener("focus", () => {
    if (!document.hidden) {
      checkVersionNow();
    }
  });

  window.addEventListener("pageshow", (event) => {
    if (event.persisted) {
      checkVersionNow();
    }
    if (!document.hidden) {
      connect();
    }
  });

  window.addEventListener("pagehide", disconnect);

  if (!document.hidden) {
    connect();
  }
})();

// Realtime in-app Notifications (Bell + unread badge + dropdown + live SSE toast alerts).
(function () {
  "use strict";

  document.addEventListener("DOMContentLoaded", () => {
    const roots = Array.from(document.querySelectorAll("[data-notif-root]")).filter(
      (el) => el instanceof HTMLElement
    );
    if (roots.length === 0) {
      return;
    }

    const role = (roots[0].dataset.notifRole || "").trim();
    if (!role) {
      return;
    }
    const userScope = (roots[0].dataset.notifUser || "").trim();
    const storageScope = userScope ? `${role}.${userScope}` : role;

    const svgNs = "http://www.w3.org/2000/svg";
    const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    const readKey = `cci.notif.read.${storageScope}`;
    const toastedKey = `cci.notif.toasted.${storageScope}`;
    const pendingToastKey = "cci.notif.pendingToast";
    const maxStoredIds = 200;

    let currentItems = [];
    let fetchInFlight = null;

    function loadIdSet(storage, key) {
      try {
        const raw = storage.getItem(key);
        if (!raw) {
          return new Set();
        }
        const parsed = JSON.parse(raw);
        if (Array.isArray(parsed)) {
          return new Set(parsed.filter((v) => typeof v === "string"));
        }
      } catch {
        // Ignore storage errors in restricted environments.
      }
      return new Set();
    }

    function saveIdSet(storage, key, idSet) {
      try {
        const arr = Array.from(idSet);
        const trimmed = arr.length > maxStoredIds ? arr.slice(arr.length - maxStoredIds) : arr;
        storage.setItem(key, JSON.stringify(trimmed));
      } catch {
        // Ignore storage quota or private-mode errors.
      }
    }

    const readSet = loadIdSet(window.localStorage, readKey);
    const toastedSet = loadIdSet(window.sessionStorage, toastedKey);

    function safeHref(href) {
      if (typeof href === "string" && href.startsWith("/") && !href.startsWith("//")) {
        return href;
      }
      return "#";
    }

    function safeKind(kind) {
      return kind === "warning" || kind === "success" || kind === "error" || kind === "info"
        ? kind
        : "info";
    }

    function formatRelativeTime(isoString) {
      const ms = Date.parse(isoString);
      if (Number.isNaN(ms)) {
        return "";
      }
      const diffSec = Math.max(0, Math.floor((Date.now() - ms) / 1000));
      if (diffSec < 60) {
        return "Just now";
      }
      if (diffSec < 3600) {
        return `${Math.floor(diffSec / 60)}m ago`;
      }
      if (diffSec < 86400) {
        return `${Math.floor(diffSec / 3600)}h ago`;
      }
      if (diffSec < 604800) {
        return `${Math.floor(diffSec / 86400)}d ago`;
      }
      return new Intl.DateTimeFormat("en-US", { month: "short", day: "numeric" }).format(new Date(ms));
    }

    function createNotifToastIcon(kind) {
      const svg = document.createElementNS(svgNs, "svg");
      svg.setAttribute("class", "cci-toast-icon");
      svg.setAttribute("viewBox", "0 0 20 20");
      svg.setAttribute("aria-hidden", "true");
      svg.setAttribute("focusable", "false");

      const circle = document.createElementNS(svgNs, "circle");
      circle.setAttribute("cx", "10");
      circle.setAttribute("cy", "10");
      circle.setAttribute("r", "7.25");

      const path = document.createElementNS(svgNs, "path");
      if (kind === "success") {
        path.setAttribute("d", "m6.9 10.2 2.2 2.2 4-4.4");
      } else if (kind === "error" || kind === "warning") {
        path.setAttribute("d", "M10 6v4.5M10 13.4h.01");
      } else {
        path.setAttribute("d", "M10 9v4.6M10 6.6h.01");
      }

      svg.appendChild(circle);
      svg.appendChild(path);
      return svg;
    }

    function showNotificationToast(item) {
      if (!item || typeof item.title !== "string") {
        return;
      }

      let region = document.querySelector(".cci-toast-region");
      if (!region) {
        region = document.createElement("div");
        region.className = "cci-toast-region";
        const container = document.getElementById("main-content") || document.body;
        container.appendChild(region);
      }

      const kind = safeKind(item.kind);
      const toast = document.createElement("div");
      toast.className = `cci-toast cci-toast-${kind} cci-toast-notif`;
      toast.setAttribute("role", kind === "error" ? "alert" : "status");
      toast.setAttribute("aria-live", "polite");

      const icon = createNotifToastIcon(kind);

      const link = document.createElement("a");
      link.className = "cci-toast-notif-link";
      const toastHref = safeHref(item.href);
      link.href = toastHref;
      link.addEventListener("click", (event) => {
        if (toastHref === "#") {
          event.preventDefault();
        }
        if (typeof item.id === "string" && item.id) {
          readSet.add(item.id);
          saveIdSet(window.localStorage, readKey, readSet);
          renderAll();
        }
      });

      const title = document.createElement("strong");
      title.className = "cci-toast-notif-title";
      title.textContent = item.title;

      const msg = document.createElement("span");
      msg.className = "cci-toast-notif-msg";
      msg.textContent = typeof item.message === "string" ? item.message : "";

      link.appendChild(title);
      link.appendChild(msg);

      const closeBtn = document.createElement("button");
      closeBtn.type = "button";
      closeBtn.className = "cci-toast-close";
      closeBtn.setAttribute("aria-label", "Dismiss notification");
      const closeSvg = document.createElementNS(svgNs, "svg");
      closeSvg.setAttribute("viewBox", "0 0 20 20");
      closeSvg.setAttribute("aria-hidden", "true");
      closeSvg.setAttribute("focusable", "false");
      const closePath = document.createElementNS(svgNs, "path");
      closePath.setAttribute("d", "m6 6 8 8M14 6l-8 8");
      closeSvg.appendChild(closePath);
      closeBtn.appendChild(closeSvg);

      let timer = 0;
      const close = () => {
        window.clearTimeout(timer);
        toast.classList.add("is-leaving");
        window.setTimeout(() => toast.remove(), reduceMotion ? 0 : 220);
      };

      closeBtn.addEventListener("click", close);
      toast.addEventListener("keydown", (event) => {
        if (event.key === "Escape") {
          close();
        }
      });

      let remaining = 7000;
      let startedAt = 0;
      let isHovered = false;
      let isFocused = false;
      let isPaused = true;

      const pause = () => {
        if (isPaused) {
          return;
        }
        isPaused = true;
        window.clearTimeout(timer);
        timer = 0;
        remaining = Math.max(0, remaining - (Date.now() - startedAt));
      };

      const resume = () => {
        if (isHovered || isFocused || !isPaused) {
          return;
        }
        isPaused = false;
        window.clearTimeout(timer);
        startedAt = Date.now();
        timer = window.setTimeout(close, Math.max(remaining, 1500));
      };

      toast.addEventListener("mouseenter", () => {
        isHovered = true;
        pause();
      });
      toast.addEventListener("mouseleave", () => {
        isHovered = false;
        resume();
      });
      toast.addEventListener("focusin", () => {
        isFocused = true;
        pause();
      });
      toast.addEventListener("focusout", (event) => {
        if (!(event.relatedTarget instanceof Node) || !toast.contains(event.relatedTarget)) {
          isFocused = false;
          resume();
        }
      });

      toast.appendChild(icon);
      toast.appendChild(link);
      toast.appendChild(closeBtn);
      region.appendChild(toast);
      resume();
    }

    function consumePendingToast() {
      try {
        const raw = window.sessionStorage.getItem(pendingToastKey);
        if (!raw) {
          return;
        }
        window.sessionStorage.removeItem(pendingToastKey);
        const parsed = JSON.parse(raw);
        if (parsed && parsed.scope === storageScope && parsed.item) {
          showNotificationToast(parsed.item);
        }
      } catch {
        // Ignore malformed or restricted storage.
      }
    }

    function renderRoot(root) {
      const trigger = root.querySelector("[data-notif-trigger]");
      const badge = root.querySelector("[data-notif-badge]");
      const markAllBtn = root.querySelector("[data-notif-mark-all]");
      const list = root.querySelector("[data-notif-list]");

      const unreadCount = currentItems.filter((item) => !readSet.has(item.id)).length;

      if (badge instanceof HTMLElement) {
        badge.hidden = unreadCount === 0;
        badge.textContent = unreadCount > 99 ? "99+" : String(unreadCount);
      }

      if (trigger instanceof HTMLElement) {
        trigger.setAttribute(
          "aria-label",
          unreadCount > 0 ? `Notifications (${unreadCount} unread)` : "Notifications"
        );
      }

      if (markAllBtn instanceof HTMLElement) {
        markAllBtn.hidden = unreadCount === 0;
      }

      if (!(list instanceof HTMLElement)) {
        return;
      }

      list.replaceChildren();

      if (currentItems.length === 0) {
        const empty = document.createElement("p");
        empty.className = "cci-notif-empty";
        empty.textContent = "You're all caught up.";
        list.appendChild(empty);
        return;
      }

      const fragment = document.createDocumentFragment();
      for (const item of currentItems) {
        const isUnread = !readSet.has(item.id);
        const link = document.createElement("a");
        link.className = isUnread ? "cci-notif-item is-unread" : "cci-notif-item";
        const itemHref = safeHref(item.href);
        link.href = itemHref;

        const dot = document.createElement("span");
        dot.className = `cci-notif-dot cci-notif-dot-${safeKind(item.kind)}`;
        dot.setAttribute("aria-hidden", "true");

        const body = document.createElement("span");
        body.className = "cci-notif-body";

        const row = document.createElement("span");
        row.className = "cci-notif-row";

        const title = document.createElement("span");
        title.className = "cci-notif-title";
        title.textContent = item.title || "";

        const time = document.createElement("time");
        time.className = "cci-notif-time";
        if (typeof item.timestampUtc === "string") {
          time.dateTime = item.timestampUtc;
          time.textContent = formatRelativeTime(item.timestampUtc);
        }

        row.appendChild(title);
        row.appendChild(time);

        const msg = document.createElement("span");
        msg.className = "cci-notif-msg";
        msg.textContent = item.message || "";

        body.appendChild(row);
        body.appendChild(msg);

        link.appendChild(dot);
        link.appendChild(body);

        if (isUnread) {
          const pip = document.createElement("span");
          pip.className = "cci-notif-unread-pip";
          pip.setAttribute("aria-hidden", "true");
          link.appendChild(pip);
        }

        link.addEventListener("click", (event) => {
          if (itemHref === "#") {
            event.preventDefault();
          }
          readSet.add(item.id);
          saveIdSet(window.localStorage, readKey, readSet);
          renderAll();
        });

        fragment.appendChild(link);
      }

      list.appendChild(fragment);
    }

    function renderAll() {
      for (const root of roots) {
        renderRoot(root);
      }
    }

    function setPanelOpen(root, open) {
      const trigger = root.querySelector("[data-notif-trigger]");
      const panel = root.querySelector("[data-notif-panel]");
      if (!(trigger instanceof HTMLElement) || !(panel instanceof HTMLElement)) {
        return;
      }
      panel.hidden = !open;
      trigger.setAttribute("aria-expanded", String(open));
    }

    function closeAllPanels(exceptRoot) {
      for (const root of roots) {
        if (root !== exceptRoot) {
          setPanelOpen(root, false);
        }
      }
    }

    for (const root of roots) {
      const trigger = root.querySelector("[data-notif-trigger]");
      const panel = root.querySelector("[data-notif-panel]");
      const markAllBtn = root.querySelector("[data-notif-mark-all]");

      if (trigger instanceof HTMLElement && panel instanceof HTMLElement) {
        trigger.addEventListener("click", (event) => {
          event.stopPropagation();
          const willOpen = panel.hidden;
          closeAllPanels(root);
          setPanelOpen(root, willOpen);
          if (willOpen) {
            renderRoot(root);
          }
        });
      }

      if (markAllBtn instanceof HTMLElement) {
        markAllBtn.addEventListener("click", () => {
          for (const item of currentItems) {
            readSet.add(item.id);
          }
          saveIdSet(window.localStorage, readKey, readSet);
          renderAll();
        });
      }
    }

    document.addEventListener("click", (event) => {
      if (!(event.target instanceof Node)) {
        return;
      }
      for (const root of roots) {
        if (!root.contains(event.target)) {
          setPanelOpen(root, false);
        }
      }
    });

    document.addEventListener("keydown", (event) => {
      if (event.key !== "Escape") {
        return;
      }
      for (const root of roots) {
        const panel = root.querySelector("[data-notif-panel]");
        const trigger = root.querySelector("[data-notif-trigger]");
        if (panel instanceof HTMLElement && !panel.hidden) {
          setPanelOpen(root, false);
          if (trigger instanceof HTMLElement) {
            trigger.focus();
          }
        }
      }
    });

    async function fetchNotifications(options) {
      const isInitial = Boolean(options?.isInitial);
      const willReload = Boolean(options?.willReload);

      if (fetchInFlight) {
        return fetchInFlight;
      }

      fetchInFlight = (async () => {
        try {
          const response = await fetch("/live/notifications", {
            cache: "no-store",
            credentials: "same-origin",
            headers: { Accept: "application/json" },
          });
          if (!response.ok) {
            return;
          }
          const data = await response.json();
          const items = Array.isArray(data?.items)
            ? data.items.filter((i) => i && typeof i.id === "string")
            : [];

          currentItems = items;
          renderAll();

          if (isInitial) {
            for (const item of items) {
              toastedSet.add(item.id);
            }
            saveIdSet(window.sessionStorage, toastedKey, toastedSet);
            return;
          }

          const unseen = items.filter((item) => !toastedSet.has(item.id));
          if (unseen.length === 0) {
            return;
          }

          for (const item of unseen) {
            toastedSet.add(item.id);
          }
          saveIdSet(window.sessionStorage, toastedKey, toastedSet);

          if (willReload) {
            try {
              window.sessionStorage.setItem(
                pendingToastKey,
                JSON.stringify({ scope: storageScope, item: unseen[0] })
              );
            } catch {
              // Ignore storage errors.
            }
          } else {
            for (const item of unseen.slice(0, 2)) {
              showNotificationToast(item);
            }
          }
        } catch {
          // Ignore transient offline errors.
        } finally {
          fetchInFlight = null;
        }
      })();

      return fetchInFlight;
    }

    window.__cciBeforeLiveReload = () => fetchNotifications({ isInitial: false, willReload: true });

    window.addEventListener("cci:live-update", (event) => {
      if (event instanceof CustomEvent && event.detail?.willReload) {
        return;
      }
      fetchNotifications({ isInitial: false, willReload: false });
    });

    consumePendingToast();
    fetchNotifications({ isInitial: true, willReload: false });
  });
})();
