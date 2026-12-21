import { PROTOCOL_VERSION, ROOM_ID } from "./protocol.ts";

export { Room } from "./room.ts";

const ROOM_PATH = /^\/v1\/rooms\/([^/]+)\/connect$/;

export default {
	async fetch(request, _env, ctx): Promise<Response> {
		const url = new URL(request.url);

		if (url.pathname === "/" || url.pathname === "/v1/health") {
			return Response.json({ service: "borderless-computing-relay", protocol: PROTOCOL_VERSION });
		}

		const match = ROOM_PATH.exec(url.pathname);
		if (match === null) {
			return new Response("Not found", { status: 404 });
		}
		const roomId = match[1] ?? "";
		if (!ROOM_ID.test(roomId)) {
			return new Response("Invalid room", { status: 400 });
		}
		if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") {
			return new Response("Expected a WebSocket upgrade", { status: 426 });
		}

		const stub = ctx.exports.Room.getByName(roomId);
		return stub.fetch(request);
	},
} satisfies ExportedHandler<Env>;
