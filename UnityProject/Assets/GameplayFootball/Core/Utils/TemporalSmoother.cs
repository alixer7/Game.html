// Port of TemporalValue / TemporalSmoother from src/utils.{hpp,cpp}.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Keeps the last few timestamped values (boost::circular_buffer of 3 + ceil(history / 10) entries) and
// returns the value 'history_ms' before a given time, linearly interpolated (lerped for quaternions).

using System;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;

namespace GameplayFootball.Utils
{
    public struct TemporalValue<T>
    {
        public T data;
        public ulong time_ms;
    }

    public sealed class TemporalSmoother<T>
    {
        private readonly RingBuffer<TemporalValue<T>> values;
        private readonly Func<T, T, float, T> mixData;
        private readonly T defaultData; // what a default-constructed TemporalValue<T> holds (identity for quaternions)

        public TemporalSmoother(Func<T, T, float, T> mixData, T defaultData)
        {
            this.mixData = mixData;
            this.defaultData = defaultData;
            int snapshotSize = 3 + (int)MathF.Ceiling(temporalSmoother_history_ms / 10.0f); // not sure how to calculate proper number? (original)
            values = new RingBuffer<TemporalValue<T>>(snapshotSize);
        }

        public void SetValue(T data, ulong valueTime_ms)
        {
            values.PushBack(new TemporalValue<T> { data = data, time_ms = valueTime_ms }); // circular: overwrites the oldest when full
        }

        /// <summary>get interpolated measurement, history_ms before currentTime_ms</summary>
        public T GetValue(ulong currentTime_ms, ulong history_ms = temporalSmoother_history_ms)
        {
            if (values.Count == 0) return defaultData;
            if (values.Count == 1) return values[0].data; // only one value yet

            ulong now_ms = currentTime_ms;
            ulong targetTime_ms = 0;
            if (history_ms <= now_ms) targetTime_ms = now_ms - history_ms; // this makes sure targetTime_ms won't become negative

            // find the 2 values we need
            TemporalValue<T> value1 = new TemporalValue<T> { data = defaultData, time_ms = 0 };
            TemporalValue<T> value2 = new TemporalValue<T> { data = defaultData, time_ms = 0 };

            for (int i = 0; i < values.Count; i++)
            {
                TemporalValue<T> iter = values[i];
                if (iter.time_ms <= targetTime_ms)
                {
                    value1 = iter;
                }
                else if (iter.time_ms > targetTime_ms)
                {
                    value2 = iter;
                    break;
                }
            }

            if (value1.time_ms == 0) return value2.data;
            if (value2.time_ms == 0) return value1.data;

            float bias = NormalizedClamp(targetTime_ms, value1.time_ms, Math.Max(value2.time_ms, value1.time_ms + 1));
            return mixData(value1.data, value2.data, bias);
        }

        public void Clear()
        {
            values.Clear();
        }
    }

    public static class TemporalSmoothers
    {
        public static TemporalSmoother<Vector3> CreateVector3()
        {
            return new TemporalSmoother<Vector3>((data1, data2, bias) => data1 * (1.0f - bias) + data2 * bias, new Vector3(0));
        }

        public static TemporalSmoother<float> CreateFloat()
        {
            return new TemporalSmoother<float>((data1, data2, bias) => data1 * (1.0f - bias) + data2 * bias, 0.0f);
        }

        public static TemporalSmoother<Quaternion> CreateQuaternion()
        {
            return new TemporalSmoother<Quaternion>((data1, data2, bias) => data1.GetLerped(bias, data2), Quaternion.Identity);
        }
    }
}
