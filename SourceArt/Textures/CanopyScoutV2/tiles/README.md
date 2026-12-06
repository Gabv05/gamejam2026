# Canopy Scout texture pack

The atlas shows the generated source swatches. Each material folder contains four 256 × 256 PNG tiles with blended edges for repeat sampling.

- Base color uses sRGB.
- Tangent-space normals use OpenGL (+Y). Invert green for DirectX (−Y).
- Read normals, roughness, and metalness as linear data. Normal detail is estimated from the swatch luminance. Roughness is artist-assigned with subtle luminance variation. Metalness is white for bronze and black for the other surfaces.

Apply these tiles to material slots or bake them onto the character's UVs. Face and eye paint, hair-card opacity, garment seams, outsole tread, and mesh AO require a character-specific UV and geometry pass.
