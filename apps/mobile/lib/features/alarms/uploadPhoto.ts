/**
 * Photo upload helper for service-case attachments.
 *
 * The flow is:
 *   1. Ask the API for a pre-signed blob URL (`POST /api/v1/service-cases/upload-url`).
 *   2. PUT the image bytes directly to blob storage with `x-ms-blob-type: BlockBlob`.
 *   3. Return the `photoId` the API gave us — this is what we pass back in
 *      the `NewCaseDraft.photoIds` array.
 *
 * Kept framework-agnostic so the unit tests don't need RN or expo running.
 */

import { api } from "@/lib/api/client";

export interface UploadUrlResponse {
  readonly photoId: string;
  readonly uploadUrl: string;
  readonly contentType: string;
  /** Absolute seconds — used for diagnostics only; the caller doesn't inspect it. */
  readonly expiresAtEpochSeconds: number;
}

export interface UploadUrlRequest {
  readonly fileName: string;
  readonly contentType: string;
  readonly byteLength: number;
}

/**
 * Request a pre-signed upload URL from the API. The server allocates a
 * `photoId` and returns a time-limited SAS URL bound to a specific blob
 * path. The content-type is echoed back so the caller uses the same header
 * value on the PUT.
 */
export async function requestUploadUrl(
  req: UploadUrlRequest,
): Promise<UploadUrlResponse> {
  return api<UploadUrlResponse>("/api/v1/service-cases/upload-url", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(req),
  });
}

/**
 * Upload raw bytes to the pre-signed URL. `blob` is the `Blob` that
 * `fetch(localFileUri).then(r => r.blob())` returned on device.
 *
 * @throws When the PUT comes back non-2xx. The caller maps this to a
 *   user-facing toast since we can't surface storage failures through the
 *   problem-details pipeline (the request doesn't go through our API).
 */
export async function putBlob(
  uploadUrl: string,
  blob: Blob,
  contentType: string,
): Promise<void> {
  const res = await fetch(uploadUrl, {
    method: "PUT",
    headers: {
      "content-type": contentType,
      "x-ms-blob-type": "BlockBlob",
    },
    body: blob,
  });
  if (!res.ok) {
    throw new Error(`Upload fejlede: ${res.status}`);
  }
}

/**
 * Fetch a local file URI (typically `file://...` from expo-image-picker)
 * and return its `Blob` + size + best-guess content-type.
 *
 * React Native's fetch polyfill resolves `file://` URIs synchronously on
 * most platforms, which is why this works without a native module.
 */
export async function fileUriToBlob(uri: string): Promise<{
  blob: Blob;
  byteLength: number;
  contentType: string;
}> {
  const res = await fetch(uri);
  const blob = await res.blob();
  const contentType = blob.type && blob.type.length > 0 ? blob.type : "image/jpeg";
  return { blob, byteLength: blob.size, contentType };
}

/** Infer a sensible filename from a local URI. Defaults to `photo.jpg`. */
export function fileNameFromUri(uri: string, fallback = "photo.jpg"): string {
  const last = uri.split("/").pop();
  if (!last || last.length === 0) return fallback;
  // Strip query strings — expo sometimes appends `?...` on iOS.
  const [clean] = last.split("?");
  return clean && clean.length > 0 ? clean : fallback;
}

/**
 * Full upload convenience wrapper — request URL, PUT bytes, return photoId.
 * Fails fast with a thrown error the caller can surface via `Alert`.
 */
export async function uploadPhotoFromUri(uri: string): Promise<string> {
  const { blob, byteLength, contentType } = await fileUriToBlob(uri);
  const fileName = fileNameFromUri(uri);
  const ticket = await requestUploadUrl({ fileName, contentType, byteLength });
  await putBlob(ticket.uploadUrl, blob, ticket.contentType);
  return ticket.photoId;
}
