shader_type spatial;
render_mode cull_disabled, skip_vertex_transform;
// Leaves of the island. Light goes through them, and the wind moves what is far from the root.
#include "water.gdshaderinc"
uniform sampler2D diff : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform sampler2D cut : hint_default_white, filter_linear_mipmap;
uniform sampler2D nor : hint_normal, filter_linear_mipmap_anisotropic;
uniform vec3 tint = vec3(1.0);
uniform float textured = 1.0; // 0: colour from tint, UV.x along the leaf and UV.y across
uniform vec3 tip = vec3(0.45, 0.42, 0.10);
uniform float sway = 0.05;    // metres at one metre from the root
uniform float reach = 0.0;    // shrinks away before this distance; 0: always there
uniform float time = 0.0;
uniform float gust = 0.4;
varying vec3 wpos;

void vertex() {
	vec3 base = MODEL_MATRIX[3].xyz;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float far = textured > 0.5 ? max(wpos.y - base.y, 0.0) : UV.x * 2.4;
	float ph = time * (1.1 + gust) + base.x * 0.31 + base.z * 0.23;
	float amp = sway * far * (0.35 + gust * 1.3);
	wpos += vec3(sin(ph) + 0.4 * sin(ph * 2.7 + wpos.x), 0.35 * sin(ph * 1.7 + wpos.z * 2.0 + far), 0.8 * cos(ph * 0.83)) * amp;
	if (reach > 0.0) wpos = mix(base, wpos, smoothstep(reach, reach * 0.8, distance(base.xz, CAMERA_POSITION_WORLD.xz)));
	// Straight to the view: no matrix to invert for each vertex.
	mat3 turn = mat3(VIEW_MATRIX) * mat3(MODEL_MATRIX);
	VERTEX = (VIEW_MATRIX * vec4(wpos, 1.0)).xyz;
	NORMAL = normalize(turn * NORMAL);
	TANGENT = normalize(turn * TANGENT);
	BINORMAL = normalize(turn * BINORMAL);
}

void fragment() {
	vec3 c = tint;
	if (textured > 0.5) {
		c *= texture(diff, UV).rgb;
		ALPHA = texture(cut, UV).r;
		ALPHA_SCISSOR_THRESHOLD = 0.45;
		NORMAL_MAP = texture(nor, UV).xyz;
	} else {
		// Leaflets thinner than a pixel are read outside the triangle: without bounds they shine from afar.
		vec2 at = clamp(UV, 0.0, 1.0);
		c = mix(c, tip, smoothstep(0.72, 1.05, at.x + abs(at.y - 0.5) * 0.35)) * (0.82 + 0.36 * abs(at.y - 0.5) * 2.0);
	}
	c *= COLOR.rgb;
	ALBEDO = c * sea_light(wpos.y);
	BACKLIGHT = c * vec3(0.85, 1.0, 0.45) * 0.9;
	ROUGHNESS = 0.62;
	SPECULAR = 0.25;
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
