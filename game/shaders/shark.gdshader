shader_type spatial;
// Skin of the sharks and the swimming bend, tail last. Snout toward -Z, 2.9 m long. One body: girth, fin, hammer and stripes make the kinds.
#include "water.gdshaderinc"
uniform sampler2D skin_normal : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float phase = 0.0;
uniform float swing = 1.0;
uniform vec3 back_dark = vec3(0.012, 0.026, 0.042);
uniform vec3 back_light = vec3(0.032, 0.062, 0.092);
uniform vec3 belly = vec3(0.50, 0.54, 0.54);
uniform float girth = 1.0;
uniform float hammer = 0.0;
uniform float stripes = 0.0;
uniform float fin = 1.0;
varying vec3 op;
varying vec3 wpos;
varying vec3 on;

void vertex() {
	op = VERTEX;
	on = NORMAL;
	// Fuller around the chest, a taller back fin, and for the hammerhead a snout drawn out sideways and cut short.
	VERTEX.xy *= mix(1.0, girth, smoothstep(1.0, 0.2, VERTEX.z));
	VERTEX.y += max(VERTEX.y - 0.24, 0.0) * (fin - 1.0) * smoothstep(0.75, 0.45, abs(VERTEX.z));
	// u: from the neck to the tip of the snout. w: how wide the sculpted head is there, so that the hammer gets straight edges.
	float u = clamp((-1.05 - VERTEX.z) / 0.385, 0.0, 1.0);
	float w = max(0.216 * (1.0 - 0.42 * u) * sqrt(max(1.0 - pow(u, 12.0), 0.0)), 0.02);
	float head = hammer * smoothstep(0.0, 0.30, u);
	VERTEX.x *= mix(1.0, 0.50 / w, head);
	VERTEX.y *= 1.0 - head * 0.55;
	VERTEX.z += hammer * u * 0.385 * 0.45;
	float t = clamp((VERTEX.z + 1.1) / 2.5, 0.0, 1.0);
	float amp = 0.03 + 0.24 * t * t;
	float k = 2.3;
	float f = phase - VERTEX.z * k;
	VERTEX.x += sin(f) * amp * swing;
	float slope = (-k * cos(f) * amp + sin(f) * 0.48 * t / 2.5) * swing;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize(vec3(NORMAL.x, NORMAL.y, NORMAL.z - slope * NORMAL.x));
}

void fragment() {
	float mottle = texture(noise, op.zy * 0.45).r;
	float up = on.y * 0.55 + op.y * 1.5 + (mottle - 0.5) * 0.25;
	vec3 back = mix(back_dark, back_light, mottle);
	// Dark bars down the flanks, broken by the noise, fading toward the head.
	float bar = smoothstep(0.25, 0.75, sin(op.z * 21.0 + (texture(noise, op.zy * 0.30).r - 0.5) * 7.0) * 0.5 + 0.5);
	back = mix(back, back_dark * 0.45, bar * stripes * smoothstep(-0.95, -0.35, op.z) * 0.9);
	vec3 c = mix(belly, back, smoothstep(-0.22, 0.10, up));
	c = mix(c, back * 0.55, smoothstep(0.24, 0.42, abs(op.x)) * 0.5);
	ALBEDO = c * sea_light(wpos.y);
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
	NORMAL_MAP = texture(skin_normal, UV).xyz;
	NORMAL_MAP_DEPTH = 0.8;
	ROUGHNESS = 0.42;
	SPECULAR = 0.45;
}
