shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, shadows_disabled, depth_draw_never;
// Fireflies: each drifts around its place and glows for a moment, at its own pace.
uniform float time = 0.0;
uniform float night = 0.0;
varying float glow;

void vertex() {
	vec3 at = MODEL_MATRIX[3].xyz;
	float id = INSTANCE_CUSTOM.x * 100.0;
	at += vec3(sin(time * 0.43 + id), 0.45 * sin(time * 0.71 + id * 1.7), cos(time * 0.37 + id * 2.3)) * (0.5 + INSTANCE_CUSTOM.y * 0.9);
	float beat = fract(time * (0.16 + INSTANCE_CUSTOM.z * 0.12) + INSTANCE_CUSTOM.x);
	glow = smoothstep(0.0, 0.12, beat) * (1.0 - smoothstep(0.25, 0.55, beat)) * night;
	vec4 v = VIEW_MATRIX * vec4(at, 1.0);
	// Never thinner than a pixel or so: far ones stay points of light.
	float size = max(0.075, -v.z * 0.0034) * step(0.001, glow);
	v.xy += (UV - 0.5) * 2.0 * size;
	POSITION = PROJECTION_MATRIX * v;
}

void fragment() {
	float d = length(UV - 0.5) * 2.0;
	float core = 1.0 - smoothstep(0.0, 0.35, d), halo = pow(max(1.0 - d, 0.0), 3.0);
	ALBEDO = vec3(0.75, 1.0, 0.22) * (core * 3.0 + halo * 0.7) * glow;
	FOG = vec4(0.0);
}
