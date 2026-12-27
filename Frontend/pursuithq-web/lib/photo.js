// ---------------------------------------------------------------------------
// Gets a photo ready to send.
//
// Drawing it onto a canvas does three jobs. It turns the picture the right way
// up - a phone stores a photo sideways with a note saying so, and the server
// drops that note with the rest of the metadata. It shrinks a 12-megapixel
// original to what is needed to read a page. And it turns anything the browser
// can open (HEIC on an iPhone) into a format the server accepts.
// ---------------------------------------------------------------------------

/** The server keeps no more than this, so sending more is wasted upload. */
const MAX_SIZE = 1600;

/** @returns {Promise<File>} an upright JPEG. Throws, in plain words, if it is not a picture. */
export async function preparePhoto(file) {
  let bitmap;
  try {
    bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    throw new Error("That file could not be opened as a photo. Try a JPEG or PNG, or a screenshot.");
  }

  const scale = Math.min(1, MAX_SIZE / Math.max(bitmap.width, bitmap.height));
  const canvas = document.createElement("canvas");
  canvas.width = Math.max(1, Math.round(bitmap.width * scale));
  canvas.height = Math.max(1, Math.round(bitmap.height * scale));

  const context = canvas.getContext("2d");
  // A screenshot with a see-through background would otherwise turn black.
  context.fillStyle = "#ffffff";
  context.fillRect(0, 0, canvas.width, canvas.height);
  context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  bitmap.close();

  const blob = await new Promise((resolve) => canvas.toBlob(resolve, "image/jpeg", 0.9));
  if (!blob) throw new Error("That photo could not be prepared. Try a smaller one.");

  return new File([blob], "problem.jpg", { type: "image/jpeg" });
}
