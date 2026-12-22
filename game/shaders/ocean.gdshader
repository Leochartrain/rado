shader_type spatial;
render_mode cull_disabled;

// Same Gerstner sum as src/Rado.Sim/Sea/Waves.cs. Keep in sync (ADR 0003).
uniform vec4 waves[8]; // dir.x, dir.z, steepness, wavelength
uniform int wave_count = 0;
uniform float sim_time = 0.0;
uniform float amplitude = 1.0;
uniform vec3 deep_color : source_color = vec3(0.012, 0.075, 0.095);
uniform vec3 crest_color : source_color = vec3(0.05, 0.30, 0.31);
uniform vec3 foam_color : source_color = vec3(0.90, 0.88, 0.80);
uniform sampler2D detail_normal : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D foam_noise : repeat_enable, filter_linear_mipmap;
uniform vec2 current = vec2(0.0);
uniform mat4 raft_inverse;
uniform mat4 raft_transform;
uniform float raft_radius = 0.0;

varying vec3 wpos;
varying float crest;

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
		float c = sqrt(9.81 / k);
		float f = k * (dot(w.xy, p.xz) - c * sim_time);
		float a = w.z / k * amplitude;
		float cf = cos(f);
		float sf = sin(f);
		d += vec3(w.x * a * cf, a * sf, w.y * a * cf);
		float wa = k * a;
		n -= vec3(w.x * wa * cf, wa * sf, w.y * wa * cf);
		s += w.z * sf;
	}
	p += d * fade;
	// Keep water below the deck: push the surface down inside the raft footprint.
	vec3 rl = (raft_inverse * vec4(p, 1.0)).xyz;
	if (length(rl.xz) < raft_radius + 0.5) {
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
	float dist = length(wpos - CAMERA_POSITION_WORLD);
	vec2 drift = current * sim_time;
	vec3 n1 = texture(detail_normal, (wpos.xz - drift) * 0.11 + vec2(sim_time * 0.021, 0.0)).xyz;
	vec3 n2 = texture(detail_normal, (wpos.zx - drift.yx) * 0.043 - vec2(sim_time * 0.012, sim_time * 0.008)).xyz;
	vec3 nd = normalize((n1 + n2) - 1.0);
	NORMAL_MAP = nd * 0.5 + 0.5;
	NORMAL_MAP_DEPTH = mix(0.7, 0.10, smoothstep(8.0, 160.0, dist));

	float fn = texture(foam_noise, (wpos.xz - drift) * 0.09).r * 0.6
		+ texture(foam_noise, (wpos.xz - drift) * 0.31 + 0.3).r * 0.4;
	float foam = smoothstep(0.20, 0.50, crest) * smoothstep(0.50, 0.68, fn);
	foam += smoothstep(0.66, 0.78, fn) * 0.22;
	foam *= 1.0 - smoothstep(120.0, 500.0, dist);

	ALBEDO = mix(mix(deep_color, crest_color, smoothstep(-0.15, 0.55, crest)), foam_color, clamp(foam, 0.0, 1.0));
	ROUGHNESS = mix(mix(0.08, 0.28, smoothstep(30.0, 700.0, dist)), 0.8, clamp(foam, 0.0, 1.0));
	SPECULAR = 0.5;
}
