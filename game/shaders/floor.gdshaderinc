// Same formula as src/Rado.Sim/Sea/Seabed.cs. Keep in sync.
float floor_height(vec2 p) {
	float wx = p.x + 22.0 * sin(p.y * 0.013 + 0.7) + 9.0 * sin(p.y * 0.031);
	float wz = p.y + 22.0 * sin(p.x * 0.011 + 2.1) + 9.0 * sin(p.x * 0.029);
	float canyon = 1.0 - smoothstep(0.10, 0.42, abs(sin(wx * 0.0113 + 1.9 * sin(wz * 0.0059) + 0.7)));
	float reef = smoothstep(0.85, 1.10, sin(wx * 0.0147 + 0.4) + sin(wz * 0.0163 + 1.9)) * (1.0 - canyon);
	return -15.0 + 2.6 * sin(wx * 0.023) * sin(wz * 0.019 + 1.0) + 1.1 * sin(p.x * 0.067 + 1.3 * sin(p.y * 0.041))
		+ 0.35 * sin(p.x * 0.19 + p.y * 0.13) + reef * (5.5 + 0.9 * sin(p.x * 0.34 + 1.2 * sin(p.y * 0.11)) * sin(p.y * 0.29)) - 30.0 * canyon;
}
