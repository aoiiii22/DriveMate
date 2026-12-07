const PHOTO_SIDE = 512; // px: a profile picture is shown small, so a small square is enough

/** Crops the middle square of a photo and shrinks it to 512×512 JPEG before uploading. */
export async function squarePhoto(file: File): Promise<Blob> {
  const bitmap = await createImageBitmap(file);
  const side = Math.min(bitmap.width, bitmap.height);
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = Math.min(PHOTO_SIDE, side);
  canvas.getContext('2d')!.drawImage(bitmap,
    (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, canvas.width, canvas.height);
  bitmap.close();
  const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.88));
  if (!blob) throw new Error('This photo could not be read. Try a JPEG or PNG.');
  return blob;
}
