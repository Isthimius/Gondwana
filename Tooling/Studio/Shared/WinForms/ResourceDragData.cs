using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Transport for a saved resource and any selection needed on release.</summary>
/// <remarks>Saved animations also carry a versioned JSON address for drags between tool processes.</remarks>
public abstract partial class ResourceDragData : DataObject
{
    private readonly (long Length, DateTime Modified)? _initialStamp;

    /// <summary>Gets the source address, which may omit the member until selection completes.</summary>
    public ResourceAddress Address { get; }

    private protected ResourceDragData(
        Type type,
        ResourceAddress address,
        object data,
        (long Length, DateTime Modified)? initialStamp = null) : base(type.FullName!, data)
    {
        Address = address;

        if (initialStamp is { } stamp)
        {
            _initialStamp = stamp;
            return;
        }

        var info = new FileInfo(address.Location.Path);

        if (info.Exists)
            _initialStamp = (info.Length, info.LastWriteTimeUtc);
    }

    /// <summary>Begins validation using the source version captured when the drag started.</summary>
    public AuthoringResourceReadSnapshot BeginRead()
    {
        var reads = new AuthoringResourceReadSnapshot(Address.Location.Path, _initialStamp);
        reads.Verify();
        return reads;
    }

    /// <summary>Completes any missing logical selection using the drop's resolver. Null means the user canceled.</summary>
    public IAuthoringResourceDrag? Resolve(IWin32Window owner, AuthoringResourceResolver resolver)
    {
        var payload = SelectPayload(owner, resolver);

        if (payload is not null)
            ValidateSelectedAddress(payload.Address);

        return payload;
    }

    private protected void ValidateSelectedAddress(ResourceAddress selected)
    {
        if (selected with { Member = Address.Member, FieldPath = null } != Address with { FieldPath = null } ||
            string.IsNullOrWhiteSpace(selected.Member) ||
            Address.Member is { } member && !DefinitionReferenceQuery.MembersEqual(
                Address.Location.AssetType,
                member,
                selected.Member))
            throw new InvalidDataException("The chosen member does not belong to the dragged resource.");
    }

    private protected abstract IAuthoringResourceDrag? SelectPayload(
        IWin32Window owner,
        AuthoringResourceResolver resolver);
}

/// <summary>Carries one typed authoring resource between WinForms controls on the editor UI thread.</summary>
public sealed class ResourceDragData<T> : ResourceDragData where T : class, IAuthoringResourceDrag
{
    private readonly Func<IWin32Window, AuthoringResourceResolver, T?>? _select;
    private readonly Func<IWin32Window, AuthoringResourceResolver, ResourceAddress?>? _selectMember;

    /// <summary>Gets the original payload if its logical selection was already complete.</summary>
    public T? Payload { get; }

    /// <summary>Creates a drag from a complete editor selection.</summary>
    public ResourceDragData(T payload) : this(payload, null)
    {
        if (payload is AnimationDrag animation)
            WriteAnimationTransfer(animation);
    }

    internal ResourceDragData(T payload, (long Length, DateTime Modified)? initialStamp)
        : base(typeof(T), payload.Address, payload, initialStamp) => Payload = payload;

    /// <summary>Creates a drag that completes its selection only when released onto a compatible target.</summary>
    public ResourceDragData(ResourceAddress address, Func<IWin32Window, AuthoringResourceResolver, T?> select)
        : base(typeof(T), address, address) => _select = select;

    /// <summary>Creates a deferred drag with a separate member-only selection for source import targets.</summary>
    public ResourceDragData(
        ResourceAddress address,
        Func<IWin32Window, AuthoringResourceResolver, T?> select,
        Func<IWin32Window, AuthoringResourceResolver, ResourceAddress?> selectMember)
        : this(address, select)
    {
        ArgumentNullException.ThrowIfNull(selectMember);
        _selectMember = selectMember;
    }

    /// <summary>Resolves just the logical definition member, without requesting a frame or other subresource.</summary>
    internal ResourceAddress? ResolveMember(IWin32Window owner, AuthoringResourceResolver resolver)
    {
        var selected = Address.Member is not null ? Address : _selectMember?.Invoke(owner, resolver);

        if (selected is not null)
            ValidateSelectedAddress(selected);

        return selected;
    }

    private protected override IAuthoringResourceDrag? SelectPayload(
        IWin32Window owner,
        AuthoringResourceResolver resolver) =>
        Payload ?? _select?.Invoke(owner, resolver);
}
