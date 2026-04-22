import { ApiError } from "@/lib/api/client";

describe("ApiError", () => {
  it("captures status, title, and correlation id", () => {
    const err = new ApiError({
      status: 409,
      title: "conflict",
      correlationId: "abc-123",
      detail: "Store already onboarded",
    });
    expect(err.status).toBe(409);
    expect(err.title).toBe("conflict");
    expect(err.correlationId).toBe("abc-123");
    expect(err.detail).toBe("Store already onboarded");
    expect(err.message).toBe("409 conflict");
  });

  it("omits optional fields cleanly under exactOptionalPropertyTypes", () => {
    const err = new ApiError({ status: 500, title: "boom", correlationId: "x" });
    expect(err.detail).toBeUndefined();
    expect(err.errors).toBeUndefined();
  });
});
