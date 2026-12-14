// Show an unsaved selection locally. The server validates the upload independently.
const picture = document.querySelector("[data-profile-picture]");
if (picture) {
  // Avoid silently discarding edits when switching between the independent save actions.
  const details = document.querySelector(".cci-profile-form");
  const picker = picture.querySelector('input[type="file"]');
  const preview = picture.querySelector("img");
  const message = picture.querySelector("[data-image-error]");
  if (details && picker && preview && message) {
    const allowedExtensions = [".png", ".jpg", ".jpeg", ".webp"];
    const expectedTypes = { ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".webp": "image/webp" };
    const maxBytes = 5 * 1024 * 1024;
    const problemWith = (file) => {
      if (file.size <= 0 || file.size > maxBytes) {
        return "Choose a PNG, JPG or WebP image up to 5 MB.";
      }
      const name = (file.name || "").toLowerCase();
      const dot = name.lastIndexOf(".");
      const ext = dot >= 0 ? name.slice(dot) : "";
      if (!allowedExtensions.includes(ext)) {
        return "Choose a PNG, JPG or WebP image up to 5 MB.";
      }
      if (file.type && file.type.toLowerCase() !== expectedTypes[ext]) {
        return "Choose a PNG, JPG or WebP image up to 5 MB.";
      }
      return null;
    };

    document.addEventListener("submit", (event) => {
      const changed = Array.from(details.querySelectorAll("input:not([type=hidden]), textarea"))
        .some(field => field.value !== field.defaultValue);
      const warning = event.target === details && picker.files.length
        ? "Save profile details without the selected image?"
        : picture.contains(event.target) && changed
          ? "Continue and discard your unsaved profile details?"
          : "";
      if (warning && !window.confirm(warning)) event.preventDefault();
    }, true);

    const saved = preview.getAttribute("src");
    let localUrl = null;
    const revokeLocal = () => {
      if (localUrl) {
        URL.revokeObjectURL(localUrl);
        localUrl = null;
      }
    };
    window.addEventListener("pagehide", revokeLocal);

    picker.addEventListener("change", async () => {
      revokeLocal();
      message.textContent = "";
      preview.hidden = !saved;
      if (saved) preview.src = saved;
      else preview.removeAttribute("src");
      const file = picker.files[0];
      if (!file) return;
      const problem = problemWith(file);
      if (problem) {
        picker.value = "";
        message.textContent = problem;
        return;
      }
      const url = URL.createObjectURL(file);
      localUrl = url;
      const check = new Image();
      check.src = url;
      try {
        await check.decode();
        if (localUrl !== url) return;
        preview.src = url;
        preview.hidden = false;
      } catch {
        if (localUrl !== url) return;
        revokeLocal();
        picker.value = "";
        message.textContent = "This image could not be opened. Choose another file.";
      }
    });
  }
}
