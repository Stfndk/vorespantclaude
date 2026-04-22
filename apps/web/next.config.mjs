/** @type {import('next').NextConfig} */
const nextConfig = {
  reactStrictMode: true,
  poweredByHeader: false,
  experimental: { typedRoutes: true },
  // DIS stub mode — web app is fine to proxy to the api service even when DIS is stubbed.
  async rewrites() {
    return [
      { source: "/api/proxy/:path*", destination: `${process.env.VP_API_BASE_URL ?? "http://localhost:5080"}/:path*` },
    ];
  },
};
export default nextConfig;
