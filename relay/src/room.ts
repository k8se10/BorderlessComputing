import { DurableObject } from "cloudflare:workers";
import type { PeerInfo, ServerMessage } from "./protocol.ts";
import {
	DEVICE_ID,
	MAX_DEVICES_PER_ROOM,
	MAX_MESSAGE_BYTES,
	PROTOCOL_VERSION,
	STUN_ONLY_ICE_SERVERS,
	TURN_CREDENTIAL_TTL_S,
	TURN_REQUEST_INTERVAL_MS,
	cleanName,
	parseClientMessage,
	readIceServers,
} from "./protocol.ts";

interface Attachment extends PeerInfo {
	joinedAt: number;
	lastTurnAt: number;
}

/**
 * One paired group of devices. Only does presence and passing signalling messages between them.
 * WebSockets hibernate. While idle the object is evicted and costs nothing, and "ping" keep-alives are
 * answered by the runtime without waking it. Nothing is written to storage.
 */
export class Room extends DurableObject<Env> {
	constructor(ctx: DurableObjectState, env: Env) {
		super(ctx, env);
		ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
	}

	override async fetch(request: Request): Promise<Response> {
		const url = new URL(request.url);
		const id = url.searchParams.get("device") ?? "";
		const name = cleanName(url.searchParams.get("name"));
		if (!DEVICE_ID.test(id) || name === null) {
			return new Response("Invalid device or name", { status: 400 });
		}

		// A device reconnecting (new IP, Wi-Fi blip) replaces its old socket.
		for (const old of this.ctx.getWebSockets(id)) {
			try {
				old.close(4000, "replaced");
			} catch {
				// Already closing.
			}
		}

		const others = this.peers().filter((p) => p.id !== id);
		if (others.length >= MAX_DEVICES_PER_ROOM) {
			return new Response("Room is full", { status: 409 });
		}

		const self: Attachment = {
			id,
			name,
			ip: request.headers.get("CF-Connecting-IP") ?? "",
			joinedAt: Date.now(),
			lastTurnAt: 0,
		};

		const pair = new WebSocketPair();
		const client = pair[0];
		const server = pair[1];
		this.ctx.acceptWebSocket(server, [id]);
		server.serializeAttachment(self);

		send(server, {
			t: "welcome",
			v: PROTOCOL_VERSION,
			self: toPeer(self),
			peers: others,
			turn: this.turnConfigured(),
		});
		this.broadcast({ t: "peer-joined", peer: toPeer(self) }, server);

		return new Response(null, { status: 101, webSocket: client });
	}

	override async webSocketMessage(ws: WebSocket, message: string | ArrayBuffer): Promise<void> {
		const me = attachment(ws);
		if (me === null) {
			return;
		}
		if (typeof message !== "string") {
			send(ws, { t: "error", code: "bad-message", message: "Text frames only" });
			return;
		}
		if (message.length > MAX_MESSAGE_BYTES) {
			send(ws, { t: "error", code: "too-large", message: `Max ${MAX_MESSAGE_BYTES} bytes` });
			return;
		}

		const msg = parseClientMessage(message);
		if (msg === null) {
			send(ws, { t: "error", code: "bad-message", message: "Malformed message" });
			return;
		}
		if (msg === "unknown-type") {
			send(ws, { t: "error", code: "unknown-type", message: "Unknown message type" });
			return;
		}

		switch (msg.t) {
			case "signal":
				this.relaySignal(ws, me, msg);
				return;
			case "ice-servers":
				await this.sendIceServers(ws, me);
				return;
		}
	}

	override async webSocketClose(ws: WebSocket, code: number, reason: string): Promise<void> {
		this.left(ws);
		try {
			ws.close(code, reason);
		} catch {
			// Already closed.
		}
	}

	override async webSocketError(ws: WebSocket): Promise<void> {
		this.left(ws);
	}

	private relaySignal(ws: WebSocket, me: Attachment, msg: { to: string; data: unknown }): void {
		if (!DEVICE_ID.test(msg.to) || msg.to === me.id) {
			send(ws, {
				t: "error",
				code: "bad-message",
				message: "signal needs a valid 'to' and 'data'",
			});
			return;
		}
		const targets = this.ctx.getWebSockets(msg.to).filter(isOpen);
		if (targets.length === 0) {
			send(ws, { t: "error", code: "peer-offline", message: "Peer is not connected", to: msg.to });
			return;
		}
		// The data is opaque to the relay. Peers authenticate it end-to-end with their pairing material.
		for (const target of targets) {
			send(target, { t: "signal", from: me.id, data: msg.data });
		}
	}

	private async sendIceServers(ws: WebSocket, me: Attachment): Promise<void> {
		if (!this.turnConfigured()) {
			send(ws, { t: "ice-servers", iceServers: STUN_ONLY_ICE_SERVERS, turn: false });
			return;
		}

		const now = Date.now();
		if (now - me.lastTurnAt < TURN_REQUEST_INTERVAL_MS) {
			send(ws, {
				t: "error",
				code: "rate-limited",
				message: "TURN credentials requested too often",
			});
			return;
		}
		me.lastTurnAt = now;
		ws.serializeAttachment(me);

		try {
			const res = await fetch(
				`https://rtc.live.cloudflare.com/v1/turn/keys/${this.env.TURN_KEY_ID}/credentials/generate-ice-servers`,
				{
					method: "POST",
					headers: {
						Authorization: `Bearer ${turnToken(this.env)}`,
						"Content-Type": "application/json",
					},
					body: JSON.stringify({ ttl: TURN_CREDENTIAL_TTL_S }),
				},
			);
			if (!res.ok) {
				throw new Error(`TURN API returned ${res.status}`);
			}
			const body: unknown = await res.json();
			const iceServers = readIceServers(body);
			if (iceServers === null) {
				throw new Error("TURN API response had an unexpected shape");
			}
			send(ws, {
				t: "ice-servers",
				iceServers,
				turn: true,
				ttl: TURN_CREDENTIAL_TTL_S,
			});
		} catch (error) {
			console.error("TURN credential request failed", error);
			send(ws, { t: "error", code: "turn-unavailable", message: "Could not get TURN credentials" });
			send(ws, { t: "ice-servers", iceServers: STUN_ONLY_ICE_SERVERS, turn: false });
		}
	}

	private left(ws: WebSocket): void {
		const me = attachment(ws);
		if (me === null) {
			return;
		}
		// Only announce the departure if this device has no other (newer) socket.
		const stillHere = this.ctx.getWebSockets(me.id).some((other) => other !== ws && isOpen(other));
		if (!stillHere) {
			this.broadcast({ t: "peer-left", id: me.id }, ws);
		}
	}

	private peers(): Array<PeerInfo> {
		const seen = new Map<string, PeerInfo>();
		for (const ws of this.ctx.getWebSockets()) {
			const a = attachment(ws);
			if (a !== null && isOpen(ws)) {
				seen.set(a.id, toPeer(a));
			}
		}
		return [...seen.values()];
	}

	private broadcast(msg: ServerMessage, except: WebSocket): void {
		for (const ws of this.ctx.getWebSockets()) {
			if (ws !== except && isOpen(ws)) {
				send(ws, msg);
			}
		}
	}

	private turnConfigured(): boolean {
		return isOn(this.env.TURN_ENABLED) && this.env.TURN_KEY_ID !== "" && turnToken(this.env) !== "";
	}
}

function attachment(ws: WebSocket): Attachment | null {
	const value: unknown = ws.deserializeAttachment();
	return isAttachment(value) ? value : null;
}

function isAttachment(value: unknown): value is Attachment {
	return (
		typeof value === "object" &&
		value !== null &&
		"id" in value &&
		typeof value.id === "string" &&
		"name" in value &&
		typeof value.name === "string" &&
		"ip" in value &&
		typeof value.ip === "string" &&
		"joinedAt" in value &&
		typeof value.joinedAt === "number" &&
		"lastTurnAt" in value &&
		typeof value.lastTurnAt === "number"
	);
}

/** Text bindings are typed as their literal default, so compare through a plain string. */
function isOn(flag: string): boolean {
	return flag === "true";
}

function toPeer(a: PeerInfo): PeerInfo {
	return { id: a.id, name: a.name, ip: a.ip };
}

function isOpen(ws: WebSocket): boolean {
	return ws.readyState === WebSocket.OPEN;
}

function send(ws: WebSocket, msg: ServerMessage): void {
	try {
		ws.send(JSON.stringify(msg));
	} catch {
		// The socket closed between the check and the send. Its close handler cleans up.
	}
}

/** The TURN key secret is optional (TURN is opt-in), so it isn't declared as a required binding. */
type TurnSecret = { TURN_KEY_API_TOKEN?: string };

function turnToken(env: Env & TurnSecret): string {
	return env.TURN_KEY_API_TOKEN ?? "";
}
