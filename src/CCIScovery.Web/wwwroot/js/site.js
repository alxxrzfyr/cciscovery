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

    button.addEventListener("click", () => {
      if (target.classList.contains("collapsing")) {
        return;
      }
      setCollapseState(button, target, !target.classList.contains("show"));
    });
  });

  document.querySelectorAll('[data-bs-dismiss="alert"]').forEach((button) => {
    const alert = button.closest(".alert");
    if (!(alert instanceof HTMLElement)) {
      return;
    }

    button.addEventListener("click", () => {
      alert.classList.remove("show");
      if (prefersReducedMotion || !alert.classList.contains("fade")) {
        alert.remove();
        return;
      }
      window.setTimeout(() => alert.remove(), 150);
    });
  });

  const mainNav = document.getElementById("mainNav");
  if (mainNav) {
    mainNav.addEventListener("click", (event) => {
      const link = event.target.closest("a[href]");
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
    let formatted = "";
    let caret = 0;
    let characters = 0;

    for (let index = 0; index < value.length && characters < 12; index++) {
      const character = value[index];
      const isLetterSlot = characters === 9 || characters === 10;
      const allowed = isLetterSlot ? /[A-Za-z]/ : /[0-9]/;
      if (!allowed.test(character)) {
        continue;
      }

      if (characters === 4 || characters === 9 || characters === 11) {
        formatted += "-";
      }

      formatted += character.toUpperCase();
      characters++;
      if (index < selectionStart) {
        caret = formatted.length;
      }
    }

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
        if (statusNode) {
          statusNode.textContent = "Check-in code copied to clipboard.";
        }
        resetTimer = window.setTimeout(() => {
          button.textContent = defaultLabel;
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

  const orgTemplate = document.getElementById("cci-org-options");
  if (orgTemplate instanceof HTMLTemplateElement) {
    document.querySelectorAll("select[data-hydrate-orgs]").forEach((select) => {
      if (!(select instanceof HTMLSelectElement)) {
        return;
      }
      const selected = select.getAttribute("data-selected-org") || "";
      const fragment = orgTemplate.content.cloneNode(true);
      fragment.querySelectorAll("option").forEach((option) => {
        if (option.value === selected) {
          option.remove();
        }
      });
      select.appendChild(fragment);
    });
  }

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

    const timer = window.setInterval(() => {
      remaining -= 1;
      if (remaining <= 0) {
        window.clearInterval(timer);
        node.textContent = "Ready";
        return;
      }
      node.textContent = `${remaining}s`;
    }, 1000);
  });

  const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const finePointer = window.matchMedia("(pointer: fine)").matches;
  if (!reducedMotion && finePointer) {
    document.querySelectorAll("[data-parallax-scene]").forEach((scene) => {
      const items = Array.from(scene.querySelectorAll("[data-parallax-depth]"));
      if (items.length === 0) {
        return;
      }

      let targetX = 0;
      let targetY = 0;
      let currentX = 0;
      let currentY = 0;
      let rafId = 0;

      const tick = () => {
        currentX += (targetX - currentX) * 0.09;
        currentY += (targetY - currentY) * 0.09;

        items.forEach((item) => {
          const depth = Number.parseFloat(item.getAttribute("data-parallax-depth") || "0.75");
          item.style.setProperty("--px", `${(currentX * depth).toFixed(2)}px`);
          item.style.setProperty("--py", `${(currentY * depth).toFixed(2)}px`);
        });

        if (Math.abs(targetX - currentX) > 0.05 || Math.abs(targetY - currentY) > 0.05) {
          rafId = window.requestAnimationFrame(tick);
        } else {
          rafId = 0;
        }
      };

      const schedule = () => {
        if (!rafId) {
          rafId = window.requestAnimationFrame(tick);
        }
      };

      scene.addEventListener("pointermove", (event) => {
        const rect = scene.getBoundingClientRect();
        if (rect.width <= 0 || rect.height <= 0) {
          return;
        }
        const normX = (event.clientX - rect.left) / rect.width - 0.5;
        const normY = (event.clientY - rect.top) / rect.height - 0.5;
        targetX = normX * 22;
        targetY = normY * 18;
        schedule();
      });

      scene.addEventListener("pointerleave", () => {
        targetX = 0;
        targetY = 0;
        schedule();
      });
    });
  }
});

document.addEventListener("DOMContentLoaded", () => {
  const sidebar = document.querySelector("[data-app-sidebar]");
  const toggle = document.querySelector("[data-app-nav-toggle]");
  const backdrop = document.querySelector(".cci-app-backdrop");
  if (!(sidebar instanceof HTMLElement) || !(toggle instanceof HTMLElement)) {
    return;
  }

  const setOpen = (open) => {
    sidebar.classList.toggle("is-open", open);
    document.body.classList.toggle("cci-nav-open", open);
    toggle.setAttribute("aria-expanded", String(open));
    if (backdrop instanceof HTMLElement) {
      backdrop.hidden = !open;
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
  window.matchMedia("(min-width: 992px)").addEventListener("change", (event) => {
    if (event.matches) {
      setOpen(false);
    }
  });
});
