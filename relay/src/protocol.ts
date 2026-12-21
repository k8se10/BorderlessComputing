// Wire protocol shared by the Worker and the Room Durable Object. JSON text frames.
// Clients also send the literal text "ping" as a keep-alive. The runtime answers "pong" without waking the object.

export const PROTOCOL_VERSION = 1;

/** Room IDs are SHA-256 hex digests the client derives from its pairing material (never the material itself). */
export const ROOM_ID = /^[0-9a-f]{64}$/;
/** Device IDs are random, client-generated, URL-safe identifiers. */
export const DEVICE_ID = /^[A-Za-z0-9_-]{16,64}$/;

export const MAX_DEVICES_PER_ROOM = 16;
export const MAX_MESSAGE_BYTES = 16 * 1024;
export const MAX_NAME_LENGTH = 64;
export const TURN_REQUEST_INTERVAL_MS = 60_000;
export const TURN_CREDENTIAL_TTL_S = 6 * 60 * 60;

export interface IceServer {
	urls: Array<string>;
	username?: string;
	credential?: string;
}

export const STUN_ONLY_ICE_SERVERS: Array<IceServer> = [
	{ urls: ["stun:stun.cloudflare.com:3478", "stun:stun.cloudflare.com:443"] },
];

export interface PeerInfo {
	id: string;
	name: string;
	/** Public IP the relay saw this device connect from (CF-Connecting-IP). A hint, not a guarantee. */
	ip: string;
}

export type ClientMessage = { t: "signal"; to: string; data: unknown } | { t: "ice-servers" };

export type ServerMessage =
	| { t: "welcome"; v: number; self: PeerInfo; peers: Array<PeerInfo>; turn: boolean }
	| { t: "peer-joined"; peer: PeerInfo }
	| { t: "peer-left"; id: string }
	| { t: "signal"; from: string; data: unknown }
	| { t: "ice-servers"; iceServers: Array<IceServer>; turn: boolean; ttl?: number }
	| { t: "error"; code: ErrorCode; message: string; to?: string };

export type ErrorCode =
	| "bad-message"
	| "too-large"
	| "unknown-type"
	| "peer-offline"
	| "rate-limited"
	| "turn-unavailable";

/** Strip control characters and clamp a display name. */
export function cleanName(raw: string | null): string | null {
	if (raw === null) {
		return null;
	}
	const name = Array.from(raw)
		.filter((c) => {
			const code = c.codePointAt(0) ?? 0;
			return code >= 0x20 && code !== 0x7f;
		})
		.join("")
		.trim();
	if (name.length === 0 || name.length > MAX_NAME_LENGTH) {
		return null;
	}
	return name;
}

function isObject(value: unknown): value is object {
	return typeof value === "object" && value !== null;
}

/** Parse a client frame without trusting its shape. Returns null for anything malformed. */
export function parseClientMessage(text: string): ClientMessage | "unknown-type" | null {
	let value: unknown;
	try {
		value = JSON.parse(text);
	} catch {
		return null;
	}
	if (!isObject(value) || !("t" in value) || typeof value.t !== "string") {
		return null;
	}
	switch (value.t) {
		case "signal": {
			const to = "to" in value ? value.to : undefined;
			const data = "data" in value ? value.data : undefined;
			if (typeof to !== "string" || data === undefined) {
				return null;
			}
			return { t: "signal", to, data };
		}
		case "ice-servers":
			return { t: "ice-servers" };
		default:
			return "unknown-type";
	}
}

/** Parse the iceServers list from a Cloudflare TURN API response. Returns null if it isn't the expected shape. */
export function readIceServers(body: unknown): Array<IceServer> | null {
	if (!isObject(body) || !("iceServers" in body) || !Array.isArray(body.iceServers)) {
		return null;
	}
	const servers: Array<IceServer> = [];
	for (const entry of body.iceServers) {
		const server = readIceServer(entry);
		if (server === null) {
			return null;
		}
		servers.push(server);
	}
	return servers;
}

function readIceServer(entry: unknown): IceServer | null {
	if (!isObject(entry) || !("urls" in entry)) {
		return null;
	}
	const urls = typeof entry.urls === "string" ? [entry.urls] : entry.urls;
	if (!Array.isArray(urls) || !urls.every((u) => typeof u === "string")) {
		return null;
	}
	const server: IceServer = { urls: urls.filter((u) => typeof u === "string") };
	if ("username" in entry && typeof entry.username === "string") {
		server.username = entry.username;
	}
	if ("credential" in entry && typeof entry.credential === "string") {
		server.credential = entry.credential;
	}
	return server;
}
