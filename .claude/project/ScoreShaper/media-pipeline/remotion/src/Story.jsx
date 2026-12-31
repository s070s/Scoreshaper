import { AbsoluteFill, Sequence, interpolate, useCurrentFrame } from 'remotion';
import { EndCard } from './EndCard.jsx';
import { Scene } from './Scene.jsx';

// A scene that shows a captured window (not a plain picture such as the sheet) keeps the camera and the cursor of
// the scene before it, so the picture glides from one clicked element to the next.
function isWindowScene(scene) {
  return scene.type === 'scene' && scene.image.startsWith('frames/');
}

function clickPoint(scene) {
  const box = scene.highlight;
  // Wide rows (a table line) are clicked near their left end, like a person would.
  return { x: box.x + Math.min(box.width / 2, 120), y: box.y + box.height / 2 };
}

function FadeIn({ fadeFrames, children }) {
  const frame = useCurrentFrame();
  const opacity = fadeFrames > 0 ? interpolate(frame, [0, fadeFrames], [0, 1], { extrapolateRight: 'clamp' }) : 1;
  return <AbsoluteFill style={{ opacity }}>{children}</AbsoluteFill>;
}

// Every scene starts one cross-fade earlier and lies on top of the scene before it, which gives the same timing as
// the FFmpeg version: scene starts stay on the seconds given, so the .srt times match.
export function Story({ spec }) {
  let startSeconds = 0;
  let previous = null;
  let cursorFrom = null;
  const layers = spec.scenes.map((scene, index) => {
    const fadeSeconds = index === 0 ? 0 : scene.cut ? 1 / spec.fps : spec.fadeSeconds;
    const fadeFrames = Math.round(fadeSeconds * spec.fps);
    const from = Math.round(startSeconds * spec.fps) - fadeFrames;
    const durationInFrames = Math.round((startSeconds + scene.seconds) * spec.fps) - from;

    const continues = previous !== null && isWindowScene(previous) && isWindowScene(scene);
    const content =
      scene.type === 'end' ? (
        <EndCard scene={scene} layout={spec.layout} navy={spec.navy} fadeSeconds={fadeSeconds} />
      ) : (
        <Scene
          scene={scene}
          layout={spec.layout}
          navy={spec.navy}
          fps={spec.fps}
          fadeSeconds={fadeSeconds}
          fromCrop={continues ? previous.crop : null}
          fromPoint={continues ? cursorFrom : null}
          captionChanged={previous === null || previous.caption !== scene.caption}
        />
      );

    if (scene.type === 'scene' && scene.click && scene.highlight) cursorFrom = clickPoint(scene);
    else if (!continues) cursorFrom = null;
    previous = scene;
    startSeconds += scene.seconds;
    return (
      <Sequence key={index} from={from} durationInFrames={durationInFrames} layout="none">
        <FadeIn fadeFrames={fadeFrames}>{content}</FadeIn>
      </Sequence>
    );
  });
  return <AbsoluteFill style={{ backgroundColor: spec.navy }}>{layers}</AbsoluteFill>;
}
