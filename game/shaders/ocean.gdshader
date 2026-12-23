shader_type spatial;
render_mode cull_disabled, depth_draw_always, shadows_disabled, skip_vertex_transform;

// Same Gerstner sum as src/Rado.Sim/Sea/Waves.cs. Keep in sync (ADR 0003).
uniform vec4 waves[8]; // dir.x, dir.z, steepness, wavelength
uniform float omega[8]; // from the sim: rounded so the sea loops
uniform int wave_count = 0;
uniform float sim_time = 0.0;
uniform float amplitude = 1.0;
// Clear water: what is behind the surface shows through, red fading first (Beer-Lambert).
uniform sampler2D screen_tex : hint_screen_texture, repeat_disable, filter_linear;
uniform sampler2D depth_tex : hint_depth_texture, repeat_disable, filter_nearest;
uniform vec3 absorption = vec3(0.185, 0.048, 0.034);
uniform vec3 deep_color : source_color = vec3(0.012, 0.20, 0.30);
uniform vec3 crest_color : source_color = vec3(0.10, 0.52, 0.52);
uniform vec3 water_light = vec3(1.0); // light available inside the water, from the CPU
uniform vec3 foam_color : source_color = vec3(0.90, 0.88, 0.80);
uniform sampler2D detail_normal : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D foam_noise : repeat_enable, filter_linear_mipmap_anisotropic;
// Accumulated on the CPU, so a change of current never makes the pattern slide.
uniform vec2 drift = vec2(0.0);
uniform vec2 scroll_a = vec2(0.0);
uniform vec2 scroll_b = vec2(0.0);
uniform vec3 sun_dir = vec3(0.0, 1.0, 0.0);
uniform vec3 sun_light = vec3(1.0);
uniform mat4 raft_inverse;
uniform mat4 raft_transform;
uniform float raft_radius = 0.0;
uniform vec2 raft_speed = vec2(0.0); // through the water, world XZ
uniform sampler2D raft_mask : filter_nearest, repeat_disable; // one texel per square of deck, the first one at 32, 32
uniform vec4 blood[8]; // where XZ, radius, strength
uniform bool bloody = false;
uniform float plankton = 0.0; // 0 by day, 1 in the dark
uniform vec4 stir = vec4(0.0); // the swimmer: where, and how much

uniform vec3 island = vec3(0.0); // centre XZ, and how far its surf reaches

#include "water.gdshaderinc"
varying vec3 wpos;
varying float crest;

// Metres outside the nearest square of the raft (1.5 m a side), 0 on the deck. Beyond one square: just far.
float raft_distance(vec2 l) {
	ivec2 c = ivec2(round(l / 1.5));
	float best = 9.0;
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			ivec2 s = c + ivec2(i, j);
			if (texelFetch(raft_mask, clamp(s + 32, ivec2(0), ivec2(63)), 0).r > 0.5) best = min(best, length(max(abs(l - vec2(s) * 1.5) - 0.75, 0.0)));
		}
	}
	return best;
}

void vertex() {
	vec3 p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float dist = length(p.xz - CAMERA_POSITION_WORLD.xz);
	float fade = 1.0 - smoothstep(250.0, 900.0, dist);
	vec3 d = vec3(0.0);
	vec3 n = vec3(0.0, 1.0, 0.0);
	float s = 0.0;
	for (int i = 0; i < wave_count; i++) {
		vec4 w = waves[i];
		float k = TAU / w.w;
		float f = k * dot(w.xy, p.xz) - omega[i] * sim_time;
		float a = w.z / k * amplitude;
		float cf = cos(f);
		float sf = sin(f);
		d += vec3(w.x * a * cf, a * sf, w.y * a * cf);
		float wa = k * a;
		n -= vec3(w.x * wa * cf, wa * sf, w.y * wa * cf);
		s += w.z * sf * amplitude;
	}
	p += d * fade;
	// Keep water below the deck: push the surface down under each tile.
	vec3 rl = (raft_inverse * vec4(p, 1.0)).xyz;
	if (length(rl.xz) < raft_radius + 0.6 && raft_distance(rl.xz) < 0.35) {
		rl.y = min(rl.y, -0.22);
		p = (raft_transform * vec4(rl, 1.0)).xyz;
	}
	crest = s * fade;
	wpos = p;
	mat3 view = mat3(VIEW_MATRIX);
	VERTEX = (VIEW_MATRIX * vec4(p, 1.0)).xyz;
	NORMAL = view * normalize(mix(vec3(0.0, 1.0, 0.0), n, fade));
	TANGENT = view[0];
	BINORMAL = view[2];
}

void fragment() {
	vec3 view = CAMERA_POSITION_WORLD - wpos;
	float dist = length(view);
	view /= dist;
	vec2 q = wpos.xz - drift;
	vec3 n1 = texture(detail_normal, q * 0.11 + scroll_a).xyz;
	vec3 n2 = texture(detail_normal, q.yx * 0.043 - scroll_b).xyz;
	vec3 n3 = texture(detail_normal, q * 0.43 - scroll_a * 1.7).xyz;
	vec3 nd = normalize((n1 + n2 + n3) * 2.0 - 3.0);
	NORMAL_MAP = nd * 0.5 + 0.5;
	NORMAL_MAP_DEPTH = mix(0.55, 0.12, smoothstep(6.0, 180.0, dist));

	// Foam: lace on the crests, thin streaks drifting elsewhere, a collar around the raft.
	float big = texture(foam_noise, q * 0.045).r;
	float ridge = 1.0 - abs(texture(foam_noise, q * 0.16 + big * 0.35).r * 2.0 - 1.0);
	float fine = 1.0 - abs(texture(foam_noise, q * 0.52 - big * 0.2).r * 2.0 - 1.0);
	float lace = ridge * 0.6 + fine * 0.4;
	float amount = smoothstep(0.09, 0.36, crest) * smoothstep(0.42, 0.62, big) + smoothstep(0.60, 0.74, big) * 0.35;
	vec3 rl = (raft_inverse * vec4(wpos, 1.0)).xyz;
	if (length(rl.xz) < raft_radius + 1.2) {
		// Seen from below, the deck must hide the water pushed under it, not the opposite.
		if (!FRONT_FACING && raft_distance(rl.xz) < 0.015) discard;
		float rd = raft_distance(rl.xz);
		amount = max(amount, (1.0 - smoothstep(0.02, 0.42, rd)) * 0.85);
	}
	float stirred = amount * 0.22; // for the plankton
	// Under way: a moustache at the bow, and a wake that widens and fades behind.
	float pace = length(raft_speed);
	vec2 from_raft = wpos.xz - raft_transform[3].xz;
	if (pace > 0.15 && dot(from_raft, from_raft) < 1600.0) {
		vec2 ahead = raft_speed / pace;
		float back = -dot(from_raft, ahead);
		float across = abs(from_raft.x * ahead.y - from_raft.y * ahead.x);
		float strength = clamp(pace * 0.8, 0.0, 1.0);
		float half_width = raft_radius * 0.85 + max(back, 0.0) * 0.16;
		float arms = 1.0 - smoothstep(0.0, 0.5 + max(back, 0.0) * 0.07, abs(across - half_width));
		float trail = (1.0 - smoothstep(half_width * 0.35, half_width, across)) * 0.62;
		float age = smoothstep(-raft_radius * 0.6, raft_radius * 0.5, back) * (1.0 - smoothstep(4.0 + pace * 5.0, 12.0 + pace * 12.0, back));
		amount = max(amount, (arms * 0.72 + trail * 0.8) * age * strength);
		float core = 1.0 - smoothstep(0.0, half_width * 1.15, across);
		stirred = max(stirred, (arms * 0.35 + core * core * 0.75) * age * age * strength);
		float bow = 1.0 - smoothstep(0.1, 0.9, raft_distance(rl.xz));
		stirred = max(stirred, bow * strength * 0.8);
		amount = max(amount, bow * smoothstep(0.2, -0.6, back / max(raft_radius, 1.0)) * strength);
	}
	// Surf: a white edge where the sea touches the sand, and lines of foam coming in.
	if (FRONT_FACING && distance(wpos.xz, island.xy) < island.z) {
		vec4 g = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_tex, SCREEN_UV).r, 1.0);
		float deep = wpos.y - (INV_VIEW_MATRIX * vec4(g.xyz / g.w, 1.0)).y;
		float roll = sin(deep * 5.0 + sim_time * 0.8 + big * 9.0);
		amount = max(amount, (1.0 - smoothstep(0.02, 0.32, deep)) * 1.05);
		amount = max(amount, smoothstep(0.55, 0.95, roll) * (1.0 - smoothstep(0.35, 1.5, deep)) * 0.80);
	}
	float foam = smoothstep(1.02 - amount * 0.46, 1.20 - amount * 0.36, lace) * step(0.02, amount);
	foam *= 1.0 - smoothstep(90.0, 420.0, dist);

	// Blood clouds the water where a shark was struck.
	float red = 0.0;
	if (bloody && dist < 60.0) {
		for (int i = 0; i < 8; i++) red = max(red, blood[i].w * (1.0 - smoothstep(0.15, 1.0, distance(wpos.xz, blood[i].xy) / max(blood[i].z, 0.01) + (big - 0.5) * 0.7 + (fine - 0.5) * 0.35)));
	}

	// Grazing noise is pointless far away: the detail fades into roughness.
	ROUGHNESS = mix(mix(0.045, 0.24, smoothstep(20.0, 500.0, dist)), 0.85, foam);
	SPECULAR = 0.5;
	vec3 wn = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec2 ripple = (nd.xy * 0.55 + wn.xz) * 0.05;

	if (FRONT_FACING) {
		vec4 v0 = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_tex, SCREEN_UV).r, 1.0);
		float thick = max(length(v0.xyz / v0.w) - dist, 0.0);
		vec2 uv = SCREEN_UV + ripple * clamp(thick * 0.5, 0.0, 1.0) / (1.0 + dist * 0.06);
		vec4 v1 = INV_PROJECTION_MATRIX * vec4(uv * 2.0 - 1.0, texture(depth_tex, uv).r, 1.0);
		float thick1 = length(v1.xyz / v1.w) - dist;
		// Never smear what stands in front of the water.
		if (thick1 > 0.0) thick = thick1; else uv = SCREEN_UV;
		vec3 pass = exp(-absorption * thick);
		vec3 body = mix(deep_color, crest_color, clamp(crest * 1.8 + 0.12, 0.0, 0.6)) * water_light;
		vec3 below = textureLod(screen_tex, uv, 0.0).rgb * pass + body * (1.0 - pass);
		below = mix(below, vec3(0.115, 0.006, 0.005) * water_light, red);
		float fresnel = 0.02 + 0.98 * pow(1.0 - clamp(dot(view, normalize(mix(wn, vec3(0.0, 1.0, 0.0), 0.35))), 0.0, 1.0), 5.0);
		// Light coming through thin crests when looking toward the sun.
		float through = pow(max(dot(-view, normalize(sun_dir * vec3(1.0, 0.25, 1.0))), 0.0), 3.0);
		float thin = smoothstep(0.02, 0.35, crest) * (1.0 - smoothstep(60.0, 300.0, dist));
		ALBEDO = foam_color * foam * 0.92 * mix(vec3(1.0), vec3(0.85, 0.30, 0.26), red);
		EMISSION = (below * (1.0 - fresnel) + crest_color * sun_light * through * thin * 0.35) * (1.0 - foam * 0.92);
	} else {
		// From below: Snell's window opens on the sky overhead, the rest mirrors the blue.
		float up = -view.y + (nd.x + nd.y) * 0.10 + (wn.x + wn.z) * 0.12;
		float window = smoothstep(0.60, 0.78, up);
		vec3 sky = textureLod(screen_tex, SCREEN_UV + ripple * 1.6, 0.0).rgb;
		float glint = pow(max(dot(normalize(-view + vec3(nd.x, 0.0, nd.y) * 0.22), sun_dir), 0.0), 60.0);
		ALBEDO = vec3(0.0);
		SPECULAR = 0.0;
		ROUGHNESS = 1.0;
		EMISSION = mix(sea_color(0.22 + (nd.x + wn.x * 1.5) * 0.35) * 0.95, sky * 0.35 + crest_color * water_light * 1.3, window)
			+ sun_light * glint * 0.8 + vec3(foam * 0.12) * water_light;
		EMISSION = mix(EMISSION, vec3(0.10, 0.006, 0.006) * water_light, red * 0.85);
	}
	if (plankton > 0.01 && dist < 90.0) {
		float around = distance(wpos, stir.xyz);
		stirred = max(stirred, stir.w * (1.0 - smoothstep(0.2, 2.4, around)));
		// A soft veil following the lace, and sparks that come and go.
		float spark = smoothstep(0.80, 0.97, texture(foam_noise, q * 1.9 + scroll_a * 3.0).r * 0.55 + fine * 0.55);
		float veil = stirred * stirred * (0.05 + 0.40 * lace * lace * lace);
		EMISSION += vec3(0.03, 0.42, 0.62) * plankton * (veil * 0.6 + spark * smoothstep(0.08, 0.9, stirred) * 1.1) * (1.0 - smoothstep(35.0, 90.0, dist));
	}
}
