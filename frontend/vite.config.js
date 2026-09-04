import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      "/health": "http://localhost:5107",
      "/providers": "http://localhost:5107",
      "/teams": "http://localhost:5107",
      "/clubs": "http://localhost:5107",
      "/nations": "http://localhost:5107",
      "/players": "http://localhost:5107",
      "/transfers": "http://localhost:5107",
      "/identities": "http://localhost:5107",
      "/export": "http://localhost:5107",
      "/matches": "http://localhost:5107",
      "/sync": "http://localhost:5107",
      "/catalog": "http://localhost:5107",
      "/metrics": "http://localhost:5107",
      "/paths": "http://localhost:5107"
    }
  }
});
