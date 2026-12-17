(() => {
  "use strict";

  // Client-side adapter for [MustBeTrue] checkboxes (replaces broken jQuery range checks on bool inputs).
  // Runs before DOMContentLoaded so it is registered before jquery.validate.unobtrusive parses forms.
  if (window.jQuery && window.jQuery.validator && window.jQuery.validator.unobtrusive) {
    window.jQuery.validator.addMethod("mustbetrue", function (_value, element) {
      return element instanceof HTMLInputElement && element.type === "checkbox" ? element.checked : Boolean(_value);
    });
    window.jQuery.validator.unobtrusive.adapters.addBool("mustbetrue");
  }

  document.addEventListener("DOMContentLoaded", () => {
    // Password rules strip: calm at rest, highlights cleanly on interaction or non-empty input.
    document.querySelectorAll(".cci-password-group").forEach((group) => {
      const inputs = Array.from(group.querySelectorAll('input[type="password"], input[type="text"]'));
      const syncActive = () => {
        const hasValue = inputs.some((input) => input instanceof HTMLInputElement && input.value.length > 0);
        const hasError = Boolean(group.querySelector(".field-validation-error, .input-validation-error"));
        group.classList.toggle("is-active", hasValue || hasError);
      };

      inputs.forEach((input) => {
        input.addEventListener("input", syncActive);
        input.addEventListener("blur", syncActive);
      });
      syncActive();
    });

    // Progressive 2-step wizard for Organization registration.
    document.querySelectorAll("form[data-auth-wizard]").forEach((form) => {
      if (!(form instanceof HTMLFormElement)) {
        return;
      }

      const step1Panel = form.querySelector('[data-wizard-step="1"]');
      const step2Panel = form.querySelector('[data-wizard-step="2"]');
      const stepButtons = Array.from(form.querySelectorAll("[data-wizard-goto]"));
      const nextButton = form.querySelector("[data-wizard-next]");
      const prevButton = form.querySelector("[data-wizard-prev]");

      if (!(step1Panel instanceof HTMLElement) || !(step2Panel instanceof HTMLElement)) {
        return;
      }

      const panels = { 1: step1Panel, 2: step2Panel };
      const initialStep = form.dataset.initialStep === "2" ? 2 : 1;
      let currentStep = initialStep;

      const getValidator = () => {
        if (window.jQuery && typeof window.jQuery === "function") {
          const jqForm = window.jQuery(form);
          const validator = jqForm.data("validator");
          if (validator && typeof validator.element === "function") {
            return validator;
          }
        }
        return null;
      };

      const validateStep1 = () => {
        const fieldNames = ["OrganizationName", "ShortCode", "Bio"];
        const fields = fieldNames
          .map((name) => form.elements.namedItem(name))
          .filter((el) => el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement);

        const validator = getValidator();
        let firstInvalid = null;

        for (const field of fields) {
          const valid = validator ? Boolean(validator.element(field)) : field.checkValidity();
          if (!valid && !firstInvalid) {
            firstInvalid = field;
          }
        }

        const logoClientError = form.querySelector("[data-logo-client-error]");
        const logoInput = form.querySelector("[data-logo-input]");
        const hasLogoError = logoClientError instanceof HTMLElement && !logoClientError.hidden;

        if (firstInvalid) {
          if (!validator) {
            firstInvalid.reportValidity();
          }
          firstInvalid.focus({ preventScroll: true });
          return false;
        }

        // Logo is optional: if a previously rejected file was already cleared, clear the stale warning so Step 2 is not blocked.
        if (hasLogoError) {
          const hasAttachedFile = logoInput instanceof HTMLInputElement && Boolean(logoInput.files && logoInput.files.length > 0);
          if (!hasAttachedFile) {
            logoClientError.textContent = "";
            logoClientError.hidden = true;
            return true;
          }
          if (logoInput instanceof HTMLElement) {
            logoInput.focus({ preventScroll: true });
          }
          return false;
        }

        return true;
      };

      const showStep = (step, options = {}) => {
        const target = step === 2 ? 2 : 1;
        currentStep = target;

        panels[1].hidden = target !== 1;
        panels[2].hidden = target !== 2;

        stepButtons.forEach((button) => {
          const buttonStep = Number.parseInt(button.getAttribute("data-wizard-goto") || "1", 10);
          const isActive = buttonStep === target;
          const isComplete = buttonStep < target;
          button.classList.toggle("is-active", isActive);
          button.classList.toggle("is-complete", isComplete);
          if (isActive) {
            button.setAttribute("aria-current", "step");
          } else {
            button.removeAttribute("aria-current");
          }
        });

        if (options.focus) {
          const focusTarget =
            target === 2
              ? form.elements.namedItem("Email")
              : form.elements.namedItem("OrganizationName");
          if (focusTarget instanceof HTMLElement) {
            focusTarget.focus({ preventScroll: true });
          }
        }
      };

      if (nextButton instanceof HTMLElement) {
        nextButton.addEventListener("click", () => {
          if (validateStep1()) {
            showStep(2, { focus: true });
          }
        });
      }

      if (prevButton instanceof HTMLElement) {
        prevButton.addEventListener("click", () => {
          showStep(1, { focus: true });
        });
      }

      stepButtons.forEach((button) => {
        button.addEventListener("click", () => {
          const targetStep = Number.parseInt(button.getAttribute("data-wizard-goto") || "1", 10);
          if (targetStep === currentStep) {
            return;
          }
          if (targetStep === 1) {
            showStep(1, { focus: true });
          } else if (validateStep1()) {
            showStep(2, { focus: true });
          }
        });
      });

      // Prevent Enter in Step 1 text inputs from prematurely submitting empty Step 2 fields.
      step1Panel.addEventListener("keydown", (event) => {
        if (
          event.key === "Enter" &&
          currentStep === 1 &&
          event.target instanceof HTMLInputElement &&
          event.target.type !== "file"
        ) {
          event.preventDefault();
          if (validateStep1()) {
            showStep(2, { focus: true });
          }
        }
      });

      form.classList.add("is-wizard-ready");
      showStep(initialStep, { focus: false });

      // Clean logo uploader with instant preview and ShortCode monogram fallback.
      const picker = form.querySelector("[data-logo-picker]");
      const fileInput = form.querySelector("[data-logo-input]");
      const img = form.querySelector("[data-logo-img]");
      const monogram = form.querySelector("[data-logo-monogram]");
      const icon = form.querySelector("[data-logo-icon]");
      const pickLabel = form.querySelector("[data-logo-pick-label]");
      const clearButton = form.querySelector("[data-logo-clear]");
      const hintNode = form.querySelector("[data-logo-hint]");
      const clientError = form.querySelector("[data-logo-client-error]");
      const serverError = form.querySelector('[data-valmsg-for="LogoFile"]');
      const shortCodeInput = form.querySelector("[data-logo-shortcode]");

      if (
        !(picker instanceof HTMLElement) ||
        !(fileInput instanceof HTMLInputElement) ||
        !(img instanceof HTMLImageElement)
      ) {
        return;
      }

      const defaultHint = hintNode ? hintNode.textContent || "" : "";
      const maxBytes = 5 * 1024 * 1024;
      const allowedTypes = {
        "image/png": [".png"],
        "image/jpeg": [".jpg", ".jpeg"],
        "image/webp": [".webp"],
      };
      let objectUrl = "";

      const revokeUrl = () => {
        if (objectUrl) {
          URL.revokeObjectURL(objectUrl);
          objectUrl = "";
        }
      };

      const formatSize = (bytes) =>
        bytes >= 1024 * 1024
          ? `${(bytes / (1024 * 1024)).toFixed(1)} MB`
          : `${Math.max(1, Math.round(bytes / 1024))} KB`;

      const setLogoError = (message) => {
        if (!(clientError instanceof HTMLElement)) {
          return;
        }
        clientError.textContent = message;
        clientError.hidden = !message;
      };

      const syncFallbackVisual = () => {
        if (objectUrl) {
          return;
        }
        const rawCode =
          shortCodeInput instanceof HTMLInputElement
            ? shortCodeInput.value.replace(/[^A-Za-z0-9]/g, "").toUpperCase().slice(0, 4)
            : "";
        const hasCode = rawCode.length > 0;
        if (monogram instanceof HTMLElement) {
          monogram.textContent = rawCode;
          monogram.hidden = !hasCode;
        }
        if (icon instanceof Element) {
          icon.toggleAttribute("hidden", hasCode);
        }
      };

      const clearLogo = () => {
        revokeUrl();
        fileInput.value = "";
        img.removeAttribute("src");
        img.hidden = true;
        picker.classList.remove("has-image");
        if (pickLabel instanceof HTMLElement) {
          pickLabel.textContent = "Upload logo";
        }
        if (clearButton instanceof HTMLElement) {
          clearButton.hidden = true;
        }
        if (hintNode instanceof HTMLElement) {
          hintNode.textContent = defaultHint;
        }
        syncFallbackVisual();
      };

      const validateFile = (file) => {
        const lowerName = file.name.toLowerCase();
        const ext = lowerName.includes(".") ? lowerName.slice(lowerName.lastIndexOf(".")) : "";
        const mime = (file.type || "").split(";")[0].trim().toLowerCase();
        const allowedExts = mime ? allowedTypes[mime] : null;
        const validType = mime
          ? Array.isArray(allowedExts) && allowedExts.includes(ext)
          : Object.values(allowedTypes).some((exts) => exts.includes(ext));

        if (!validType) {
          return "Choose a PNG, JPG, or WebP image.";
        }
        if (file.size === 0) {
          return "That file is empty. Choose another image.";
        }
        if (file.size > maxBytes) {
          return `That image is ${formatSize(file.size)}. Logos can be up to 5 MB.`;
        }
        return "";
      };

      fileInput.addEventListener("change", () => {
        const file = fileInput.files && fileInput.files[0];
        if (!file) {
          clearLogo();
          setLogoError("");
          return;
        }

        const error = validateFile(file);
        if (error) {
          clearLogo();
          setLogoError(error);
          return;
        }

        if (serverError instanceof HTMLElement) {
          serverError.textContent = "";
        }
        setLogoError("");
        revokeUrl();
        objectUrl = URL.createObjectURL(file);
        img.src = objectUrl;
        img.hidden = false;
        if (monogram instanceof HTMLElement) {
          monogram.hidden = true;
        }
        if (icon instanceof Element) {
          icon.setAttribute("hidden", "");
        }
        picker.classList.add("has-image");
        if (pickLabel instanceof HTMLElement) {
          pickLabel.textContent = "Change logo";
        }
        if (clearButton instanceof HTMLElement) {
          clearButton.hidden = false;
        }
        if (hintNode instanceof HTMLElement) {
          hintNode.textContent = `${file.name} · ${formatSize(file.size)}`;
        }
      });

      if (clearButton instanceof HTMLElement) {
        clearButton.addEventListener("click", () => {
          setLogoError("");
          clearLogo();
          fileInput.focus({ preventScroll: true });
        });
      }

      if (shortCodeInput instanceof HTMLInputElement) {
        shortCodeInput.addEventListener("input", syncFallbackVisual);
      }

      window.addEventListener("pagehide", revokeUrl);
      syncFallbackVisual();
    });
  });
})();
