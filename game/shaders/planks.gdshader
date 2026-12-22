shader_type spatial;
// Provisional weathered wood: planks, seams, grain, nails. Object-space, no texture asset.
uniform vec3 dry : source_color = vec3(0.46, 0.39, 0.31);
uniform vec3 dark : source_color = vec3(0.20, 0.15, 0.11);
uniform float plank_width = 0.2;
uniform float along_x = 1.0;
uniform float wet = 0.15;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
varying vec3 op;
varying vec3 on;

void vertex() { op = VERTEX; on = NORMAL; }

void fragment() {
	vec2 uv = abs(on.y) > 0.5 ? op.xz : vec2(op.x + op.z, op.y * 1.4);
	if (along_x < 0.5) uv = uv.yx;
	float seed = floor(uv.y / plank_width);
	float edge = abs(fract(uv.y / plank_width) - 0.5) * 2.0;
	float h = fract(sin(seed * 91.7 + NODE_POSITION_WORLD.y * 0.0) * 437.5);
	float grain = texture(noise, vec2(uv.x * 0.35 + h * 7.0, uv.y * 5.0)).r;
	float fine = texture(noise, vec2(uv.x * 1.3 + h, uv.y * 22.0)).r;
	vec3 c = mix(dark, dry, smoothstep(0.25, 0.75, grain * 0.65 + fine * 0.35));
	c *= 0.78 + h * 0.4;
	float seam = smoothstep(0.90, 0.97, edge);
	float nail = 1.0 - smoothstep(0.010, 0.016, length(vec2(abs(uv.x) - 0.42, (fract(uv.y / plank_width) - 0.5) * plank_width)));
	c = mix(c, vec3(0.17, 0.08, 0.04), nail * 0.9);
	c = mix(c, vec3(0.015), seam);
	ALBEDO = c * mix(1.0, 0.55, wet);
	ROUGHNESS = mix(0.9, 0.35, wet);
}
