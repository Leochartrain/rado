shader_type spatial;
render_mode cull_disabled;

// Same Gerstner sum as src/Rado.Sim/Sea/Waves.cs. Keep in sync (ADR 0003).
uniform vec4 waves[8]; // dir.x, dir.z, steepness, wavelength
uniform float omega[8]; // from the sim: rounded so the sea loops
uniform int wave_count = 0;
uniform float sim_time = 0.0;
uniform float amplitude = 1.0;
uniform vec3 deep_color : source_color = vec3(0.010, 0.085, 0.110);
uniform vec3 crest_color : source_color = vec3(0.07, 0.36, 0.36);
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
uniform vec2 raft_tiles[64];
uniform int raft_tile_count = 0;

varying vec3 wpos;
varying float crest;

float raft_distance(vec2 l) {
	float best = 1e6;
	for (int i = 0; i < raft_tile_count; i++) best = min(best, distance(l, raft_tiles[i]));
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
		s += w.z * sf;
	}
	p += d * fade;
	// Keep water below the deck: push the surface down under each tile.
	vec3 rl = (raft_inverse * vec4(p, 1.0)).xyz;
	if (length(rl.xz) < raft_radius + 0.6 && raft_distance(rl.xz) < 1.0) {
		rl.y = min(rl.y, -0.22);
		p = (raft_transform * vec4(rl, 1.0)).xyz;
	}
	crest = s * fade;
	wpos = p;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(p, 1.0)).xyz;
	NORMAL = normalize(mix(vec3(0.0, 1.0, 0.0), n, fade));
	TANGENT = vec3(1.0, 0.0, 0.0);
	BINORMAL = vec3(0.0, 0.0, 1.0);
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
	float amount = smoothstep(0.16, 0.52, crest) * smoothstep(0.42, 0.62, big) + smoothstep(0.60, 0.74, big) * 0.35;
	vec3 rl = (raft_inverse * vec4(wpos, 1.0)).xyz;
	if (length(rl.xz) < raft_radius + 1.2) {
		float rd = raft_distance(rl.xz);
		amount = max(amount, (1.0 - smoothstep(0.62, 1.05, rd)) * 0.85);
	}
	float foam = smoothstep(1.02 - amount * 0.46, 1.20 - amount * 0.36, lace) * step(0.02, amount);
	foam *= 1.0 - smoothstep(90.0, 420.0, dist);

	vec3 water = mix(deep_color, crest_color, smoothstep(-0.10, 0.60, crest) * 0.75);
	ALBEDO = mix(water, foam_color, foam * 0.92);
	ROUGHNESS = mix(mix(0.07, 0.26, smoothstep(30.0, 700.0, dist)), 0.85, foam);
	SPECULAR = 0.5;
	// Light coming through thin crests when looking toward the sun.
	float through = pow(max(dot(-view, normalize(sun_dir * vec3(1.0, 0.25, 1.0))), 0.0), 3.0);
	float thin = smoothstep(0.05, 0.55, crest) * (1.0 - smoothstep(60.0, 300.0, dist));
	EMISSION = crest_color * sun_light * (through * thin * 0.55 + thin * 0.05) * (1.0 - foam);
}
