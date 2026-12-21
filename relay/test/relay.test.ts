import { exports } from "cloudflare:workers";
import { describe, expect, it } from "vite-plus/test";
import type { ServerMessage } from "../src/protocol.ts";

type MessageOf<T extends ServerMessage["t"]> = Extract<ServerMessage, { t: T }>;

function isServerMessage(value: unknown): value is ServerMessage {
	return typeof value === "object" && value !== null && "t" in value && typeof value.t === "string";
}

function isType<T extends ServerMessage["t"]>(msg: ServerMessage, type: T): msg is MessageOf<T> {
	return msg.t === type;
}

let deviceCounter = 0;

function newDeviceId(): string {
	deviceCounter += 1;
	return `test-device-${String(deviceCounter).padStart(8, "0")}`;
}

interface Client {
	ws: WebSocket;
	next<T extends ServerMessage["t"]>(type: T): Promise<MessageOf<T>>;
}

async function connect(
	room: string,
	device: string,
	name = "PC",
	ip = "203.0.113.7",
): Promise<Client> {
	const res = await exports.default.fetch(
		`https://relay.test/v1/rooms/${room}/connect?device=${device}&name=${encodeURIComponent(name)}`,
		{ headers: { Upgrade: "websocket", "CF-Connecting-IP": ip } },
	);
	expect(res.status).toBe(101);
	const ws = res.webSocket;
	if (ws === null) {
		throw new Error("no websocket");
	}
	const queue: Array<ServerMessage> = [];
	const waiters: Array<() => void> = [];
	ws.addEventListener("message", (e) => {
		if (typeof e.data === "string" && e.data !== "pong") {
			const parsed: unknown = JSON.parse(e.data);
			if (isServerMessage(parsed)) {
				queue.push(parsed);
			}
			for (const w of waiters.splice(0)) {
				w();
			}
		}
	});
	ws.accept();
	return {
		ws,
		async next<T extends ServerMessage["t"]>(type: T): Promise<MessageOf<T>> {
			for (;;) {
				const i = queue.findIndex((m) => m.t === type);
				const found = i >= 0 ? queue.splice(i, 1)[0] : undefined;
				if (found !== undefined && isType(found, type)) {
					return found;
				}
				await new Promise<void>((resolve, reject) => {
					const timer = setTimeout(() => reject(new Error(`timed out waiting for ${type}`)), 1500);
					waiters.push(() => {
						clearTimeout(timer);
						resolve();
					});
				});
			}
		},
	};
}

describe("http", () => {
	it("reports health", async () => {
		const res = await exports.default.fetch("https://relay.test/");
		expect(await res.json()).toEqual({ service: "borderless-computing-relay", protocol: 1 });
	});

	it("rejects bad room ids, non-upgrades, bad devices and unknown paths", async () => {
		const room = "a".repeat(64);
		expect((await exports.default.fetch("https://relay.test/v1/rooms/short/connect")).status).toBe(
			400,
		);
		expect(
			(await exports.default.fetch(`https://relay.test/v1/rooms/${room}/connect`)).status,
		).toBe(426);
		const bad = await exports.default.fetch(
			`https://relay.test/v1/rooms/${room}/connect?device=x&name=PC`,
			{
				headers: { Upgrade: "websocket" },
			},
		);
		expect(bad.status).toBe(400);
		expect((await exports.default.fetch("https://relay.test/nope")).status).toBe(404);
	});
});

describe("room", () => {
	it("announces peers with their public IPs and relays signals", async () => {
		const room = "b".repeat(64);
		const idA = newDeviceId();
		const idB = newDeviceId();

		const a = await connect(room, idA, "Desk", "198.51.100.1");
		const welcomeA = await a.next("welcome");
		expect(welcomeA.peers).toEqual([]);
		expect(welcomeA.self).toEqual({ id: idA, name: "Desk", ip: "198.51.100.1" });
		expect(welcomeA.turn).toBe(false);

		const b = await connect(room, idB, "Laptop", "203.0.113.9");
		const welcomeB = await b.next("welcome");
		expect(welcomeB.peers).toEqual([{ id: idA, name: "Desk", ip: "198.51.100.1" }]);
		expect((await a.next("peer-joined")).peer).toEqual({
			id: idB,
			name: "Laptop",
			ip: "203.0.113.9",
		});

		a.ws.send(JSON.stringify({ t: "signal", to: idB, data: { kind: "offer", blob: "x" } }));
		expect(await b.next("signal")).toEqual({
			t: "signal",
			from: idA,
			data: { kind: "offer", blob: "x" },
		});

		b.ws.close(1000, "bye");
		expect(await a.next("peer-left")).toEqual({ t: "peer-left", id: idB });
	});

	it("reports offline peers and rejects malformed messages", async () => {
		const a = await connect("c".repeat(64), newDeviceId());
		await a.next("welcome");

		a.ws.send(JSON.stringify({ t: "signal", to: newDeviceId(), data: 1 }));
		expect((await a.next("error")).code).toBe("peer-offline");

		a.ws.send("not json");
		expect((await a.next("error")).code).toBe("bad-message");

		a.ws.send(JSON.stringify({ t: "what" }));
		expect((await a.next("error")).code).toBe("unknown-type");

		a.ws.send(JSON.stringify({ t: "signal", to: "x", data: "y".repeat(20_000) }));
		expect((await a.next("error")).code).toBe("too-large");
	});

	it("replaces a reconnecting device without announcing it left", async () => {
		const room = "d".repeat(64);
		const idA = newDeviceId();
		const idB = newDeviceId();
		const a = await connect(room, idA);
		await a.next("welcome");
		const b1 = await connect(room, idB, "Laptop", "203.0.113.1");
		await b1.next("welcome");
		await a.next("peer-joined");

		const b2 = await connect(room, idB, "Laptop", "203.0.113.2");
		const welcome = await b2.next("welcome");
		expect(welcome.peers).toEqual([expect.objectContaining({ id: idA })]);
		expect((await a.next("peer-joined")).peer).toEqual({
			id: idB,
			name: "Laptop",
			ip: "203.0.113.2",
		});

		await expect(a.next("peer-left")).rejects.toThrow(/timed out/);
	});

	it("gives STUN only when TURN is not enabled", async () => {
		const a = await connect("e".repeat(64), newDeviceId());
		await a.next("welcome");
		a.ws.send(JSON.stringify({ t: "ice-servers" }));
		const msg = await a.next("ice-servers");
		expect(msg.turn).toBe(false);
		expect(JSON.stringify(msg.iceServers)).toContain("stun.cloudflare.com");
	});
});
