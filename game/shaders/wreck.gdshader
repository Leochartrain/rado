shader_type spatial;
render_mode cull_disabled;
// A length of the old ship. Its own X runs from stern to bow; the planks end in a jagged line.
#include "water.gdshaderinc"
uniform sampler2D diff : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D nor : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float from = -100.0;
uniform float to = 100.0;
uniform float time = 0.0;
varying vec3 op;
varying vec3 wpos;
varying vec3 wn;

void vertex() {
	op = VERTEX;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	// Each plank breaks at its own length.
	float plank = floor(op.y * 3.6) + floor(op.z * 1.7) * 7.0;
	float jag = (fract(sin(plank * 12.99) * 437.5) - 0.5) * 2.4 + (textureLod(noise, op.yz * 0.7, 0.0).r - 0.5);
	if (op.x < from + jag * 0.5 || op.x > to + jag * 0.5) discard;
	// Holes eaten in the hull.
	float hole = textureLod(noise, op.xy * vec2(0.055, 0.10) + op.z * 0.03, 0.0).r;
	if (hole > 0.735 && op.y < 3.5) discard;
	float g = texture(noise, op.xy * 0.31 + op.z * 0.2).r;
	vec3 c = texture(diff, UV).rgb;
	float grey = dot(c, vec3(0.33));
	float wet = smoothstep(0.6, -0.6, wpos.y);
	c = mix(c, vec3(grey) * vec3(0.80, 0.86, 0.72), 0.55 * wet);
	float up = normalize(wn).y;
	c = mix(c, vec3(0.13, 0.18, 0.07) * (0.5 + g), wet * smoothstep(0.35, 0.9, up * 0.7 + g * 0.6));
	c = mix(c, vec3(0.36, 0.35, 0.27), wet * smoothstep(0.72, 0.80, texture(noise, op.xy * 0.37 + op.z * 0.3).r) * smoothstep(0.45, 0.6, texture(noise, op.xy * 2.3).r) * 0.45);
	c *= mix(1.0, 0.45, smoothstep(0.735, 0.70, hole) * step(0.70, hole));
	ALBEDO = c * sea_light(wpos.y) * (0.85 + 1.0 * sea_caustics(noise, wpos, time) * max(up, 0.0));
	NORMAL_MAP = texture(nor, UV).xyz;
	NORMAL_MAP_DEPTH = 1.2;
	ROUGHNESS = 0.95;
	SPECULAR = 0.15;
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
