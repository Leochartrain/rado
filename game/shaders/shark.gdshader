shader_type spatial;
// Skin of a blue shark (slate back, white belly) and the swimming bend, tail last. Snout toward -Z, 2.9 m long.
#include "water.gdshaderinc"
uniform sampler2D skin_normal : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float phase = 0.0;
uniform float swing = 1.0;
varying vec3 op;
varying vec3 wpos;
varying vec3 on;

void vertex() {
	op = VERTEX;
	on = NORMAL;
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
	vec3 back = mix(vec3(0.012, 0.026, 0.042), vec3(0.032, 0.062, 0.092), mottle);
	vec3 c = mix(vec3(0.50, 0.54, 0.54), back, smoothstep(-0.22, 0.10, up));
	c = mix(c, back * 0.55, smoothstep(0.24, 0.42, abs(op.x)) * 0.5);
	ALBEDO = c * sea_light(wpos.y);
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
	NORMAL_MAP = texture(skin_normal, UV).xyz;
	NORMAL_MAP_DEPTH = 0.8;
	ROUGHNESS = 0.42;
	SPECULAR = 0.45;
}
