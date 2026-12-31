import { Composition } from 'remotion';
import { Story } from './Story.jsx';

// remotion-lib.ps1 writes one spec per video and format and passes it with --props, so the size and the length
// come from the spec; the numbers below are only placeholders for the Remotion Studio.
export function Root() {
  return (
    <Composition
      id="Story"
      component={Story}
      width={1920}
      height={1080}
      fps={30}
      durationInFrames={30}
      defaultProps={{ spec: null }}
      calculateMetadata={({ props }) => ({
        width: props.spec.width,
        height: props.spec.height,
        fps: props.spec.fps,
        durationInFrames: props.spec.totalFrames,
      })}
    />
  );
}
