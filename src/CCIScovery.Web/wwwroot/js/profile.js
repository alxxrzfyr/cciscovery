// Show an unsaved selection locally. The server validates the upload independently.
const picture = document.querySelector("[data-profile-picture]");
if (picture) {
  // Avoid silently discarding edits when switching between the independent save actions.
  const details = document.querySelector(".cci-profile-form");
  const picker = picture.querySelector('input[type="file"]');
  const preview = picture.querySelector("img");
  const message = picture.querySelector("[data-image-error]");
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
  let localUrl;
  picker.addEventListener("change", async () => {
    if (localUrl) URL.revokeObjectURL(localUrl);
    localUrl = null;
    message.textContent = "";
    preview.hidden = !saved;
    if (saved) preview.src = saved;
    else preview.removeAttribute("src");
    const file = picker.files[0];
    if (!file) return;
    if (file.size > 5 * 1024 * 1024 || !["image/png", "image/jpeg", "image/webp"].includes(file.type)) {
      picker.value = "";
      message.textContent = "Choose a PNG, JPG or WebP image up to 5 MB.";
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
      picker.value = "";
      message.textContent = "This image could not be opened. Choose another file.";
    }
  });
}
