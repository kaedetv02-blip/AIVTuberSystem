#!/usr/bin/env node

/**
 * TikTok LIVE Studio browser-source helper.
 * Serves only the battle-overlay files over HTTP; Unity continues to own :8080.
 *
 * Usage: node Tools/serve-tiktok-overlay.js [--port 8081]
 */
const http = require("http");
const fs = require("fs");
const path = require("path");
const { URL } = require("url");

const DEFAULT_PORT = 8081;
const args = process.argv.slice(2);
const requestedPortIndex = args.findIndex((arg) => arg === "--port" || arg === "-p");
const requestedPort = requestedPortIndex >= 0 ? Number(args[requestedPortIndex + 1]) : DEFAULT_PORT;
const port = Number.isInteger(requestedPort) && requestedPort > 0 && requestedPort < 65536
  ? requestedPort
  : DEFAULT_PORT;

const overlayRoot = path.resolve(__dirname, "..", "Assets", "StreamingAssets", "TikTokOverlay");
const defaultDocument = "tiktok-live-battle-overlay.html";
const contentTypes = {
  ".css": "text/css; charset=utf-8",
  ".gif": "image/gif",
  ".htm": "text/html; charset=utf-8",
  ".html": "text/html; charset=utf-8",
  ".ico": "image/x-icon",
  ".jpeg": "image/jpeg",
  ".jpg": "image/jpeg",
  ".js": "text/javascript; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".png": "image/png",
  ".svg": "image/svg+xml",
  ".webp": "image/webp",
};

function send(response, statusCode, contentType, body) {
  response.writeHead(statusCode, {
    "Content-Type": contentType,
    "Cache-Control": "no-store, max-age=0",
    "Access-Control-Allow-Origin": "*",
  });
  response.end(body);
}

const server = http.createServer((request, response) => {
  if (request.method !== "GET" && request.method !== "HEAD") {
    send(response, 405, "text/plain; charset=utf-8", "Method Not Allowed");
    return;
  }

  let pathname;
  try {
    pathname = decodeURIComponent(new URL(request.url, "http://127.0.0.1").pathname);
  } catch {
    send(response, 400, "text/plain; charset=utf-8", "Bad Request");
    return;
  }

  if (pathname === "/healthz") {
    send(response, 200, "application/json; charset=utf-8", '{"ok":true}');
    return;
  }

  const requestedFile = pathname === "/" ? defaultDocument : pathname.replace(/^[/\\]+/, "");
  const filePath = path.resolve(overlayRoot, requestedFile);
  const belongsToOverlay = filePath === overlayRoot || filePath.startsWith(`${overlayRoot}${path.sep}`);
  if (!belongsToOverlay) {
    send(response, 403, "text/plain; charset=utf-8", "Forbidden");
    return;
  }

  fs.stat(filePath, (statError, stat) => {
    if (statError || !stat.isFile()) {
      send(response, 404, "text/plain; charset=utf-8", "Not Found");
      return;
    }

    const contentType = contentTypes[path.extname(filePath).toLowerCase()] || "application/octet-stream";
    response.writeHead(200, {
      "Content-Type": contentType,
      "Content-Length": stat.size,
      "Cache-Control": "no-store, max-age=0",
      "Access-Control-Allow-Origin": "*",
    });

    if (request.method === "HEAD") {
      response.end();
      return;
    }

    const stream = fs.createReadStream(filePath);
    stream.on("error", () => {
      if (!response.headersSent) {
        send(response, 500, "text/plain; charset=utf-8", "Internal Server Error");
      } else {
        response.destroy();
      }
    });
    stream.pipe(response);
  });
});

server.on("error", (error) => {
  if (error.code === "EADDRINUSE") {
    console.error(`Port ${port} is already in use. Start with --port <number> to use another port.`);
  } else {
    console.error(error);
  }
  process.exitCode = 1;
});

server.listen(port, "0.0.0.0", () => {
  console.log("TikTok overlay HTTP server is running.");
  console.log(`Browser source URL: http://127.0.0.1:${port}/`);
  console.log(`Local network URL:  http://192.168.1.14:${port}/`);
  console.log(`Health check:       http://127.0.0.1:${port}/healthz`);
  console.log("Press Ctrl+C to stop it.");
});
