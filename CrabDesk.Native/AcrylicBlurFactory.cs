using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using WinRT;
using ABI.Windows.Graphics.Effects;
using IGraphicsEffect = Windows.Graphics.Effects.IGraphicsEffect;
using IGraphicsEffectSource = Windows.Graphics.Effects.IGraphicsEffectSource;

namespace CrabDesk.Native;

/// <summary>Describes a Direct2D Gaussian blur to the system compositor without Win2D.</summary>
public static class AcrylicBlurFactory
{
    public const string SourceName = "Backdrop";
    private const string EffectName = "BackdropBlur";
    private const string AmountName = "BlurAmount";
    public const string AmountPath = EffectName + "." + AmountName;

    public static CompositionEffectFactory CreateFactory(Compositor compositor) =>
        compositor.CreateEffectFactory(new Blur(), [AmountPath]);

    [WinRTExposedType(typeof(EffectInterfaces))]
    private sealed class Blur : IGraphicsEffect
    {
        public string Name { get; set; } = EffectName;
        public IGraphicsEffectSource Source { get; } = new CompositionEffectSourceParameter(SourceName);
    }

    // CsWinRT projects IGraphicsEffect and its source, but the compositor also
    // queries the IUnknown-based interface from windows.graphics.effects.interop.h.
    private sealed unsafe class EffectInterfaces : IWinRTExposedTypeDetails
    {
        private const int InvalidArgument = unchecked((int)0x80070057);
        private const int NullPointer = unchecked((int)0x80004003);
        private static readonly Guid GaussianBlur = new("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5");
        private static readonly Guid PropertyValue = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
        private static readonly nint InteropVtable = CreateVtable();

        public ComWrappers.ComInterfaceEntry[] GetExposedInterfaces() =>
        [
            new() { IID = IGraphicsEffectMethods.IID, Vtable = IGraphicsEffectMethods.AbiToProjectionVftablePtr },
            new() { IID = IGraphicsEffectSourceMethods.IID, Vtable = IGraphicsEffectSourceMethods.AbiToProjectionVftablePtr },
            new() { IID = new("2FC57384-A068-44D7-A331-30982FCF7177"), Vtable = InteropVtable }
        ];

        private static nint CreateVtable()
        {
            // All instances share this type-lifetime table. The CsWinRT wrapper
            // supplies QueryInterface, AddRef and Release for the same identity.
            var table = (nint*)ComWrappersSupport.AllocateVtableMemory(typeof(EffectInterfaces), 9 * sizeof(nint));
            *(WinRT.Interop.IUnknownVftbl*)table = ComWrappersSupport.IUnknownVftbl;
            table[3] = (nint)(delegate* unmanaged[Stdcall]<nint, Guid*, int>)&GetEffectId;
            table[4] = (nint)(delegate* unmanaged[Stdcall]<nint, char*, uint*, uint*, int>)&GetNamedPropertyMapping;
            table[5] = (nint)(delegate* unmanaged[Stdcall]<nint, uint*, int>)&GetPropertyCount;
            table[6] = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)&GetProperty;
            table[7] = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)&GetSource;
            table[8] = (nint)(delegate* unmanaged[Stdcall]<nint, uint*, int>)&GetSourceCount;
            return (nint)table;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetEffectId(nint self, Guid* id)
        {
            if (id == null) return NullPointer;
            *id = GaussianBlur;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetNamedPropertyMapping(nint self, char* name, uint* index, uint* mapping)
        {
            if (name == null || index == null || mapping == null) return NullPointer;
            *index = 0; // D2D1_GAUSSIANBLUR_PROP_STANDARD_DEVIATION
            *mapping = 1; // GRAPHICS_EFFECT_PROPERTY_MAPPING_DIRECT
            return MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name).Equals(
                AmountName, StringComparison.OrdinalIgnoreCase) ? 0 : InvalidArgument;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetPropertyCount(nint self, uint* count)
        {
            if (count == null) return NullPointer;
            *count = 3;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetProperty(nint self, uint index, nint* result)
        {
            if (result == null) return NullPointer;
            *result = 0;
            if (index > 2) return InvalidArgument;
            try
            {
                // d2d1effects.h: standard deviation (Single), balanced optimization
                // and hard border mode (both UInt32). Keep the boxed types distinct.
                object value = index == 0 ? (object)0f : 1u;
                using var box = ComWrappersSupport.CreateCCWForObject(value);
                return box.TryAs(PropertyValue, out *result);
            }
            catch (Exception error) { return error.HResult; }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetSource(nint self, uint index, nint* result)
        {
            if (result == null) return NullPointer;
            *result = 0;
            if (index != 0) return InvalidArgument;
            try
            {
                var effect = ComWrappersSupport.FindObject<Blur>(self);
                *result = MarshalInterface<IGraphicsEffectSource>.FromManaged(effect.Source);
                return 0;
            }
            catch (Exception error) { return error.HResult; }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetSourceCount(nint self, uint* count)
        {
            if (count == null) return NullPointer;
            *count = 1;
            return 0;
        }
    }
}
