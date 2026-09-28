import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      "/health": "http://localhost:5107",
      "/providers": "http://localhost:5107",
      "/integrations": { target: "http://localhost:5107", timeout: 60000 },
      "/teams": "http://localhost:5107",
      "/clubs": "http://localhost:5107",
      "/nations": "http://localhost:5107",
      "/players": "http://localhost:5107",
      "/transfers": { target: "http://localhost:5107", timeout: 1800000 },
      "/identities": "http://localhost:5107",
      "/export": "http://localhost:5107",
      "/matches": "http://localhost:5107",
      "/sync": "http://localhost:5107",
      "/catalog": "http://localhost:5107",
      "/metrics": "http://localhost:5107",
      "/paths": "http://localhost:5107",
      "/databases": { target: "http://localhost:5107", timeout: 300000 },
      "/database": { target: "http://localhost:5107", timeout: 300000 },
      "/editor": { target: "http://localhost:5107", timeout: 180000 },
      "/window": { target: "http://localhost:5107", timeout: 1800000 },
      "/reviews": { target: "http://localhost:5107", timeout: 1800000 }
    }
  }
});
