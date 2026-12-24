// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Collections.Generic;
using System.Drawing;

namespace MouseWithoutBorders.Class
{
    /// <summary>Borderless Computing: where PCs go when nobody has arranged their screens yet, following MWB's grid.</summary>
    internal static class GridPlacement
    {
        /// <summary>
        /// Offsets for up to four PCs by grid position (null: no PC there), each given as the box around its monitors.
        /// One row: side by side, tops aligned. Two rows: 0 1 over 2 3, all touching at the middle point, so neighbours
        /// share an edge whatever their sizes.
        /// </summary>
        internal static Point?[] Offsets(IReadOnlyList<Rectangle?> boxes, bool oneRow)
        {
            var offsets = new Point?[boxes.Count];
            int x = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (boxes[i] is not Rectangle box)
                {
                    continue;
                }

                if (oneRow || i > 3)
                {
                    offsets[i] = new Point(x - box.Left, -box.Top);
                    x += box.Width;
                }
                else
                {
                    offsets[i] = new Point(i % 2 == 0 ? -box.Right : -box.Left, i < 2 ? -box.Bottom : -box.Top);
                }
            }

            return offsets;
        }
    }
}
