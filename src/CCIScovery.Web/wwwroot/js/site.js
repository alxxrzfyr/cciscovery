document.addEventListener("DOMContentLoaded", () => {
  const mainNav = document.getElementById("mainNav");
  if (mainNav) {
    mainNav.addEventListener("click", (event) => {
      const link = event.target.closest("a[href]");
      if (link?.hash && link.pathname === window.location.pathname &&
          link.search === window.location.search && mainNav.classList.contains("show")) {
        window.bootstrap?.Collapse.getInstance(mainNav)?.hide();
      }
    });
  }

  document.querySelectorAll("button[data-toggle-password]").forEach((button) => {
    const targetId = button.getAttribute("aria-controls") || button.dataset.target?.replace(/^#/, "");
    const input = targetId ? document.getElementById(targetId) : null;

    if (!(input instanceof HTMLInputElement) || !["password", "text"].includes(input.type)) {
      return;
    }

    button.setAttribute("aria-pressed", String(input.type === "text"));
    button.addEventListener("click", (event) => {
      event.preventDefault();
      const visible = input.type === "password";
      input.type = visible ? "text" : "password";
      button.setAttribute("aria-pressed", String(visible));
    });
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
});
