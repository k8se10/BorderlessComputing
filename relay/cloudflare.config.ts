import { bindings, defineConfig, exports } from "cf/config";
import * as entrypoint from "./src/index.ts" with { type: "cf-worker" };

// Borderless Computing rendezvous Worker. Peers use it ONLY to find each other.
// No input, clipboard or file data ever passes through it. Designed to stay well inside the Workers free tier.
export default defineConfig({
	worker: {
		name: "borderless-computing-relay",
		compatibilityDate: "2026-12-16",
		entrypoint,
		// Logs only. Traces and Issues are off to stay free-tier.
		observability: {
			enabled: true,
			logs: { enabled: true },
		},
		exports: {
			// One object per paired group ("room"). Hibernating WebSockets, no storage used.
			Room: exports.durableObject({ storage: "sqlite" }),
		},
		env: {
			// Cloudflare TURN is an opt-in last resort, OFF by default (the peers carry the cost, not Cloudflare).
			// To enable it: set TURN_ENABLED to "true", put the TURN key ID here, and add the key secret
			// as the TURN_KEY_API_TOKEN Worker secret.
			TURN_ENABLED: bindings.text("false"),
			TURN_KEY_ID: bindings.text(""),
		},
	},
});
