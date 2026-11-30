// Port of blunted2/src/types/spatial.{hpp,cpp}
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// The derived-transform caching is ported AS IS: SetPosition/SetRotation(..., updateSpatialData: false)
// do NOT invalidate the derived caches; only RecursiveUpdateSpatialData() does (Animation::Apply relies
// on exactly this: it sets all joints without updates, then updates once from the root).
// The original's mutexes are not needed: the simulation is single threaded.

namespace GameplayFootball.Blunted
{
    public enum e_LocalMode
    {
        e_LocalMode_Relative,
        e_LocalMode_Absolute
    }

    public enum e_SpatialDataType
    {
        e_SpatialDataType_Position,
        e_SpatialDataType_Rotation,
        e_SpatialDataType_Both
    }

    public abstract class Spatial
    {
        protected string name;
        protected Spatial parent;

        protected Vector3 position;
        protected Quaternion rotation;
        protected Vector3 scale;

        bool _dirty_DerivedPosition;
        bool _dirty_DerivedRotation;
        bool _dirty_DerivedScale;
        Vector3 _cache_DerivedPosition;
        Quaternion _cache_DerivedRotation = Quaternion.Identity;
        Vector3 _cache_DerivedScale;

        protected e_LocalMode localMode;

        // Lockable<AABBCache>
        protected bool aabbDirty;
        protected AABB aabb;

        protected Spatial(string name)
        {
            this.name = name;
            parent = null;
            localMode = e_LocalMode.e_LocalMode_Relative;
            scale.Set(1, 1, 1);
            Vector3 axis = new Vector3(0, 0, -1);
            rotation = Quaternion.Identity;
            rotation.SetAngleAxis(0, axis); // (yields z == -0.0f, exactly like the original)
            position.Set(0, 0, 0);
            aabb.Reset();
            aabbDirty = false;
            InvalidateSpatialData();
        }

        /// <summary>Copy constructor (parent is NOT copied).</summary>
        protected Spatial(Spatial src)
        {
            name = src.GetName();
            position = src.position;
            rotation = src.rotation;
            scale = src.scale;
            localMode = src.localMode;
            aabb = src.GetAABB();
            aabbDirty = false;
            parent = null;
            InvalidateSpatialData();
        }

        public abstract void Exit();

        public void SetLocalMode(e_LocalMode localMode)
        {
            this.localMode = localMode;
            InvalidateBoundingVolume();
        }

        public e_LocalMode GetLocalMode() { return localMode; }

        public void SetName(string name) { this.name = name; }
        public virtual string GetName() { return name; }

        public void SetParent(Spatial parent)
        {
            this.parent = parent;
            InvalidateBoundingVolume();
        }

        public Spatial GetParent() { return parent; }

        public virtual void SetPosition(Vector3 newPosition, bool updateSpatialData = true)
        {
            position = newPosition;
            if (updateSpatialData) RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Position);
        }

        public virtual Vector3 GetPosition() { return position; }

        public virtual void SetRotation(Quaternion newRotation, bool updateSpatialData = true)
        {
            rotation = newRotation;
            if (updateSpatialData) RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Both);
        }

        public virtual Quaternion GetRotation() { return rotation; }

        public virtual void SetScale(Vector3 newScale)
        {
            scale = newScale;
            RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Rotation);
        }

        public virtual Vector3 GetScale() { return scale; }

        public virtual Vector3 GetDerivedPosition()
        {
            if (_dirty_DerivedPosition)
            {
                if (localMode == e_LocalMode.e_LocalMode_Relative)
                {
                    if (parent != null)
                    {
                        Quaternion parentDerivedRotation = parent.GetDerivedRotation();
                        Vector3 parentDerivedScale = parent.GetDerivedScale();
                        Vector3 parentDerivedPosition = parent.GetDerivedPosition();
                        _cache_DerivedPosition.Set(parentDerivedRotation * (parentDerivedScale * GetPosition()));
                        _cache_DerivedPosition += parentDerivedPosition;
                    }
                    else
                    {
                        _cache_DerivedPosition = GetPosition();
                    }
                }
                else
                {
                    _cache_DerivedPosition = GetPosition();
                }
                _dirty_DerivedPosition = false;
            }
            return _cache_DerivedPosition;
        }

        public virtual Quaternion GetDerivedRotation()
        {
            if (_dirty_DerivedRotation)
            {
                if (localMode == e_LocalMode.e_LocalMode_Relative)
                {
                    if (parent != null)
                    {
                        _cache_DerivedRotation = (parent.GetDerivedRotation() * GetRotation()).GetNormalized();
                    }
                    else
                    {
                        _cache_DerivedRotation = GetRotation();
                    }
                }
                else
                {
                    _cache_DerivedRotation = GetRotation();
                }
                _dirty_DerivedRotation = false;
            }
            return _cache_DerivedRotation;
        }

        public virtual Vector3 GetDerivedScale()
        {
            if (_dirty_DerivedScale)
            {
                if (localMode == e_LocalMode.e_LocalMode_Relative)
                {
                    if (parent != null)
                    {
                        _cache_DerivedScale = parent.GetDerivedScale() * GetScale();
                    }
                    else
                    {
                        _cache_DerivedScale = GetScale();
                    }
                }
                else
                {
                    _cache_DerivedScale = GetScale();
                }
                _dirty_DerivedScale = false;
            }
            return _cache_DerivedScale;
        }

        public abstract void RecursiveUpdateSpatialData(e_SpatialDataType spatialDataType);

        public virtual void InvalidateBoundingVolume()
        {
            bool changed = false;
            if (aabbDirty == false)
            {
                aabbDirty = true;
                aabb.Reset();
                changed = true;
            }
            if (changed) parent?.InvalidateBoundingVolume();
        }

        public virtual void InvalidateSpatialData()
        {
            _dirty_DerivedPosition = true;
            _dirty_DerivedRotation = true;
            _dirty_DerivedScale = true;
        }

        public virtual AABB GetAABB()
        {
            return aabb;
        }
    }
}
