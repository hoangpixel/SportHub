import { Component, useMemo } from 'react';
import { Canvas, useFrame, useThree } from '@react-three/fiber';
import { PerformanceMonitor } from '@react-three/drei';
import { Bloom, EffectComposer } from '@react-three/postprocessing';
import { AdditiveBlending, Vector2 } from 'three';

const vertexShader = `
  attribute vec4 aSeed;
  uniform vec2 uStage;
  uniform float uTime;
  uniform float uDpr;
  varying float vAge;
  varying float vKind;
  varying float vAlpha;
  varying float vAngle;

  void main() {
    float kind = position.x;
    float side = position.y;
    float elapsed = uTime - 0.5;
    float lifetime = kind < 0.5 ? mix(0.65, 1.25, aSeed.x) :
      kind < 1.5 ? mix(0.55, 1.14, aSeed.x) : mix(2.0, 3.8, aSeed.x);
    float local = elapsed - aSeed.y * lifetime * 0.8;
    float age = fract(max(0.0, local) / lifetime);
    float x = (aSeed.z - 0.5) * 2.0;
    float swirl = sin(age * 7.0 + aSeed.w * 19.0 + elapsed * 2.6);
    float depth = (aSeed.w - 0.5) * 0.43;
    float widthScale = min(uStage.x, uStage.y * 2.5);
    float py = -uStage.y * 0.36;
    float px;
    float size;
    vAngle = 0.0;
    if (kind < 0.5) {
      float pinch = sin(3.14159 * pow(age, 0.72)) * (1.0 - age * 0.55);
      float burst = 1.0 + 0.24 * exp(-elapsed * 3.0);
      px = side * uStage.x * 0.42 + (x * pinch + swirl * age * 0.18) * widthScale * 0.055;
      py += age * uStage.y * mix(0.46, 0.74, aSeed.w) * burst;
      size = mix(17.0, 50.0, aSeed.w) * (0.35 + pinch) * (1.0 - age * 0.57);
    } else if (kind < 1.5) {
      float velocity = mix(0.62, 1.33, aSeed.w);
      px = side * uStage.x * 0.27 + (x * 0.072 + side * 0.035) * age * widthScale;
      py += uStage.y * (velocity * age - 0.86 * age * age);
      size = mix(9.0, 19.0, aSeed.w);
      vAngle = atan((x * 0.072 + side * 0.035) * widthScale,
        max(0.03, abs(velocity - 1.72 * age) * uStage.y));
    } else {
      px = (x * 0.47 + swirl * 0.016) * uStage.x;
      py += (aSeed.w * 0.54 + age * 0.28) * uStage.y;
      size = mix(3.0, 9.0, aSeed.w);
    }
    vKind = kind;
    vAge = age;
    vAlpha = step(0.0, local) * smoothstep(0.0, 0.12, age) * (1.0 - smoothstep(0.50, 1.0, age));
    gl_Position = projectionMatrix * modelViewMatrix * vec4(px, py, depth, 1.0);
    gl_PointSize = size * uDpr * mix(0.66, 1.2, aSeed.w);
  }
`;

const fragmentShader = `
  uniform float uCyan;
  varying float vAge;
  varying float vKind;
  varying float vAlpha;
  varying float vAngle;

  void main() {
    vec2 p = gl_PointCoord * 2.0 - 1.0;
    if (vKind > 0.5 && vKind < 1.5) {
      float c = cos(vAngle), s = sin(vAngle);
      p = mat2(c, -s, s, c) * p;
      p.x *= 6.0;
    }
    float radius = length(p);
    float soft = 1.0 - smoothstep(0.12, 1.0, radius);
    vec3 hot = mix(vec3(2.4, 1.55, 0.25), vec3(0.24, 1.85, 2.8), uCyan);
    vec3 warm = mix(vec3(1.5, 0.19, 0.014), vec3(0.025, 0.72, 1.5), uCyan);
    vec3 coal = mix(vec3(0.5, 0.025, 0.006), vec3(0.015, 0.20, 0.47), uCyan);
    float heat = clamp(1.12 - vAge - radius * 0.42, 0.0, 1.0);
    vec3 color = mix(coal, warm, smoothstep(0.05, 0.56, heat));
    color = mix(color, hot, smoothstep(0.33, 0.78, heat));
    color = mix(color, vec3(2.9, 2.8, 2.55), smoothstep(0.73, 1.0, heat));
    float alpha = vAlpha * soft * 0.38;
    if (vKind > 0.5 && vKind < 1.5) {
      color = vec3(1.95, 2.14, 2.5);
      alpha = vAlpha * soft;
    } else if (vKind > 1.5) {
      color = hot;
      alpha *= 0.65;
    }
    gl_FragColor = vec4(color, alpha);
  }
`;

function StageParticles({ epoch, themeColor }) {
  const buffers = useMemo(() => {
    const counts = [240, 96, 64];
    const positions = [];
    const seeds = [];
    for (const [kind, count] of counts.entries()) {
      for (const side of kind === 2 ? [0] : [-1, 1]) {
        for (let index = 0; index < count; index++) {
          positions.push(kind, side, 0);
          seeds.push(Math.random(), Math.random(), Math.random(), Math.random());
        }
      }
    }
    return { positions: new Float32Array(positions), seeds: new Float32Array(seeds) };
  }, []);
  const uniforms = useMemo(
    () => ({
      uStage: { value: new Vector2() },
      uTime: { value: 0 },
      uDpr: { value: 1 },
      uCyan: { value: themeColor === 'cyan' ? 1 : 0 },
    }),
    [themeColor]
  );

  useFrame(({ viewport, gl }) => {
    uniforms.uStage.value.set(viewport.width, viewport.height);
    uniforms.uDpr.value = gl.getPixelRatio();
    uniforms.uTime.value = (performance.now() - epoch.current) / 1000;
  });

  return (
    <points frustumCulled={false}>
      <bufferGeometry>
        <bufferAttribute attach="attributes-position" args={[buffers.positions, 3]} />
        <bufferAttribute attach="attributes-aSeed" args={[buffers.seeds, 4]} />
      </bufferGeometry>
      <shaderMaterial
        uniforms={uniforms}
        vertexShader={vertexShader}
        fragmentShader={fragmentShader}
        blending={AdditiveBlending}
        transparent
        depthWrite={false}
        toneMapped={false}
      />
    </points>
  );
}

class StageGraphicsBoundary extends Component {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  render() {
    return this.state.failed ? this.props.fallback : this.props.children;
  }
}

function StageResolution() {
  const setDpr = useThree((state) => state.setDpr);
  return <PerformanceMonitor onDecline={() => setDpr(1)} />;
}

export default function ChampionStageEffects({ epoch, themeColor = 'gold', fallback = null }) {
  return (
    <StageGraphicsBoundary fallback={fallback}>
      <Canvas
        className="champion-stage-canvas"
        aria-hidden="true"
        style={{ position: 'absolute', inset: 0, pointerEvents: 'none' }}
        camera={{ position: [0, 0, 5], fov: 37 }}
        dpr={[1, 1.5]}
        gl={{ alpha: true, antialias: false, powerPreference: 'high-performance' }}
      >
        <StageResolution />
        <StageParticles epoch={epoch} themeColor={themeColor} />
        <EffectComposer multisampling={0} depthBuffer={false}>
          <Bloom intensity={2.0} luminanceThreshold={0.15} mipmapBlur />
        </EffectComposer>
      </Canvas>
    </StageGraphicsBoundary>
  );
}
