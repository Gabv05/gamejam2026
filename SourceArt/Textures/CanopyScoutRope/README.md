# Canopy Scout rope for Unity

512 × 1024 seamless sage braided-rope maps for a skinned or procedural tube. U wraps around the tube and V repeats along its length. Unity import and material setup:

1. Rope_BaseColor.png → Base Map (URP/Lit) or Albedo (Standard). Keep sRGB enabled.
2. Rope_Normal.png → Normal Map. Set Texture Type to Normal map in the texture importer, click Apply, and start with normal strength 0.7.
3. Rope_MetallicSmoothness.png → Metallic Map. Disable sRGB and choose Metallic Alpha as the material's smoothness source. The red channel gives zero metalness. Alpha carries smoothness. Green is white and blue is black.
4. Set Wrap Mode to Repeat on all three textures and keep mipmaps enabled.

For each tube ring, use U = sideIndex / sideCount and V = restArcLength / metersPerRepeat. Duplicate the seam vertex with U = 1, and copy the position, normal, tangent, and bone weights from U = 0. Build UVs from the rope's rest shape and preserve them when bones move. Ensure the mesh has valid tangents for the normal map. Start with metersPerRepeat = 4 × rope diameter and leave material tiling at (1, 1). If the generator uses U along the rope, swap the UV axes at mesh generation time. The maps cover the side wall of the tube.
