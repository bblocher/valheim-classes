using UnityEngine;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Keeps a tiny, smeared copy of what the game camera just drew, for the meditation screen to show.
    /// It sits on the game camera, passes the frame through untouched, and never changes the camera itself.
    /// </summary>
    public sealed class MeditationBlur : MonoBehaviour
    {
        // The frame is squeezed to this many columns, squeezed once more to half of that, then stretched back up in
        // doubling steps. Large movement still reads. Faces, gear, and text do not.
        private const int Columns = 48;
        private const int Stretches = 2;

        private RenderTexture picture;
        private bool failed;

        /// <summary>
        /// The newest blurred frame, or null before the first one.
        /// </summary>
        public RenderTexture Picture
        {
            get { return picture; }
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!failed && source != null)
            {
                try
                {
                    Capture(source);
                }
                catch (System.Exception ex)
                {
                    // The screen stays black behind the veil when no picture can be made.
                    failed = true;
                    Release();
                    Debug.LogWarning("Valheim Classes could not blur the meditation view: " + ex.Message);
                }
            }

            // Last, so the camera's own target is the one left active.
            Graphics.Blit(source, destination);
        }

        private void OnDestroy()
        {
            Release();
        }

        private void Capture(RenderTexture source)
        {
            int rows = Mathf.Max(2, Mathf.RoundToInt(Columns * (source.height / (float)Mathf.Max(1, source.width))));
            Ensure(Columns << Stretches, rows << Stretches);

            // Halving steps average every pixel, so the small copy does not shimmer the way one big shrink would.
            RenderTexture current = source;
            while (current.width / 2 >= Columns && current.height / 2 >= rows)
            {
                current = Step(source, current, current.width / 2, current.height / 2);
            }

            current = Step(source, current, Columns, rows);
            current = Step(source, current, Columns / 2, Mathf.Max(1, rows / 2));
            for (int i = 0; i < Stretches; i++)
            {
                current = Step(source, current, Columns << i, rows << i);
            }

            Graphics.Blit(current, picture);
            if (current != source)
            {
                RenderTexture.ReleaseTemporary(current);
            }
        }

        private static RenderTexture Step(RenderTexture source, RenderTexture from, int width, int height)
        {
            RenderTexture next = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            next.filterMode = FilterMode.Bilinear;
            next.wrapMode = TextureWrapMode.Clamp;
            from.filterMode = FilterMode.Bilinear;
            Graphics.Blit(from, next);
            if (from != source)
            {
                RenderTexture.ReleaseTemporary(from);
            }

            return next;
        }

        private void Ensure(int width, int height)
        {
            if (picture != null && picture.width == width && picture.height == height)
            {
                return;
            }

            Release();

            // A format with no alpha channel: the camera's alpha is not solid, and a see-through copy would not hide anything.
            RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
                ? RenderTextureFormat.RGB111110Float
                : RenderTextureFormat.RGB565;
            picture = new RenderTexture(width, height, 0, format);
            picture.filterMode = FilterMode.Bilinear;
            picture.wrapMode = TextureWrapMode.Clamp;
            picture.Create();
        }

        private void Release()
        {
            if (picture == null)
            {
                return;
            }

            picture.Release();
            Destroy(picture);
            picture = null;
        }
    }
}
