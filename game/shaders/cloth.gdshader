shader_type spatial;
render_mode cull_disabled, shadows_disabled; // it casts a shadow but takes none: thin cloth would speckle itself
// Sail (belly pushed toward +X) or ribbon (streaming along +X).
uniform float ribbon = 0.0;
uniform float wind = 0.35;
uniform vec3 color : source_color = vec3(0.78, 0.68, 0.48);
uniform vec3 band : source_color = vec3(0.10, 0.32, 0.36);
// Years at sea: above 0, holes and a hem in shreds, never the same.
uniform float torn = 0.0;

float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
float soft(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

void vertex() {
	if (ribbon > 0.5) {
		float k = UV.x;
		float speed = 5.0 + wind * 7.0;
		VERTEX.z += sin(k * 7.0 - TIME * speed) * 0.13 * k;
		VERTEX.y += sin(k * 5.0 - TIME * speed * 0.7) * 0.05 * k - k * k * mix(0.42, 0.04, clamp(wind * 1.6, 0.0, 1.0));
	} else {
		float full = sin(UV.x * PI) * (0.35 + 0.65 * sin(clamp(UV.y, 0.0, 1.0) * PI));
		VERTEX.x += full * (0.20 + 0.22 * wind) + sin(TIME * 3.1 + UV.y * 5.0 + UV.x * 3.0) * 0.014 * (0.4 + wind);
		// Nothing holds the foot of a rag any more.
		if (torn > 0.0) VERTEX.x += sin(TIME * 2.3 + UV.y * 4.0 + torn) * 0.10 * UV.y * UV.y;
	}
}

void fragment() {
	if (ribbon > 0.5) {
		ALBEDO = mix(vec3(0.80, 0.24, 0.08), vec3(0.90, 0.82, 0.66), step(0.62, UV.x));
	} else {
		// Woven palm: over and under, sewn in three strips, with one painted band.
		if (torn > 0.0) {
			float strips = soft(vec2(UV.x * 9.0 + torn * 7.0, torn)) * 0.55 + soft(vec2(UV.x * 31.0, torn * 3.0)) * 0.14;
			float hole = soft(UV * vec2(6.0, 5.0) + torn * 11.0) * 0.7 + soft(UV * 19.0 + torn) * 0.3;
			if (UV.y > 1.0 - strips || hole > 0.80 - 0.10 * UV.y) discard;
		}
		vec2 w = UV * vec2(46.0, 46.0);
		float weave = 0.5 + 0.5 * sin(w.x * PI) * sin(w.y * PI) * sign(sin(w.x * PI * 0.5) * sin(w.y * PI * 0.5) + 0.01);
		float seam = smoothstep(0.012, 0.004, abs(fract(UV.x * 3.0) - 0.5 + 0.5 * step(1.0, 0.0)) / 3.0);
		vec3 c = color * (0.78 + 0.28 * weave);
		c = mix(c, band * (0.8 + 0.25 * weave), smoothstep(0.01, 0.0, abs(UV.y - 0.34) - 0.11));
		ALBEDO = c * (1.0 - 0.35 * seam);
	}
	ROUGHNESS = 0.95;
	SPECULAR = 0.15;
	BACKLIGHT = vec3(0.22, 0.18, 0.12);
}
