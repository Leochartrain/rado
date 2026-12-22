shader_type spatial;
render_mode cull_disabled;
// Gulls and rays: the further from the spine, the wider the beat.
uniform vec3 back : source_color = vec3(0.6);
uniform vec3 belly : source_color = vec3(0.95);
uniform vec3 tip : source_color = vec3(0.05);
uniform float tip_from = 0.55;
uniform float half_span = 0.6;
uniform float beat = 0.0;
uniform float power = 0.5;
uniform float lag = 1.5;
varying vec3 op;

void vertex() {
	op = VERTEX;
	float s = abs(VERTEX.x) / half_span;
	VERTEX.y += sin(beat - s * lag) * power * s * half_span;
}

void fragment() {
	vec3 c = FRONT_FACING ? back : belly;
	ALBEDO = mix(c, tip, smoothstep(tip_from, tip_from + 0.08, abs(op.x) / half_span));
	ROUGHNESS = 0.7;
}
