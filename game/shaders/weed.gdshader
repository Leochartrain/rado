shader_type spatial;
render_mode cull_disabled, shadows_disabled;
uniform float time = 0.0;
varying float h;
void vertex() {
	h = VERTEX.y;
	vec3 base = MODEL_MATRIX[3].xyz;
	float f = time * 0.9 + base.x * 0.4 + base.z * 0.3 + h * 2.4;
	VERTEX.x += sin(f) * 0.16 * h * h;
	VERTEX.z += cos(f * 0.8) * 0.16 * h * h;
	NORMAL = vec3(0.0, 1.0, 0.0);
}
void fragment() {
	ALBEDO = mix(vec3(0.035, 0.07, 0.03), vec3(0.22, 0.30, 0.09), h) * (0.8 + 0.4 * abs(UV.x - 0.5));
	ROUGHNESS = 0.6;
}
