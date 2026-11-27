document.addEventListener("DOMContentLoaded", () => {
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
});
