shader_type spatial;
render_mode cull_disabled, shadows_disabled;
// Fish, turtle, whale, jellyfish: two tones, spots, and a body that bends. Snout toward -Z.
#include "water.gdshaderinc"
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform vec3 back : source_color = vec3(0.2);
uniform vec3 belly : source_color = vec3(0.8);
uniform vec3 mark : source_color = vec3(0.8);
uniform float mark_scale = 2.0;
uniform float marks = 0.0;   // how much of the skin is marked
uniform float stripe = 0.0;  // a band along the flank
uniform float split = 0.0;   // height where the back meets the belly
uniform float shine = 0.3;
uniform float half_length = 0.5;
uniform float swing = 0.1;
uniform float waves = 3.0;   // bend, radians along the body
uniform float vertical = 0.0; // whales beat up and down
uniform float pulse = 0.0;   // jellyfish
uniform float phase = 0.0;
varying vec3 op;
varying vec3 wpos;

void vertex() {
	op = VERTEX;
	float ph = phase + INSTANCE_CUSTOM.x * TAU;
	float k = clamp((VERTEX.z + half_length) / (2.0 * half_length), 0.0, 1.0);
	float s = sin(ph - k * waves) * swing * (0.12 + k * k);
	VERTEX.x += s * (1.0 - vertical);
	VERTEX.y += s * vertical;
	VERTEX.xz *= 1.0 + pulse * sin(ph + VERTEX.y * 5.0) * smoothstep(0.35, -0.1, VERTEX.y);
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float n = texture(noise, op.zy * mark_scale * 0.1 + op.x * 0.07 * mark_scale).r;
	float top = smoothstep(-0.10, 0.10, (op.y - split) / half_length + (n - 0.5) * 0.12);
	vec3 c = mix(belly, back, top);
	c = mix(c, mark, smoothstep(0.58 - marks * 0.3, 0.74 - marks * 0.3, n) * step(0.01, marks));
	c = mix(c, mark, stripe * smoothstep(0.035, 0.015, abs(op.y - split - half_length * 0.03) / half_length));
	ALBEDO = c * sea_light(wpos.y);
	float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 2.0);
	EMISSION = (pulse > 0.0 ? mark * (0.10 + rim * 0.55) * sea_glow * sea_light(wpos.y) : vec3(0.0));
	ROUGHNESS = 1.0 - shine;
	SPECULAR = 0.3 + shine * 0.4;
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
