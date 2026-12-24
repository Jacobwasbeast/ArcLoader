namespace Arc.Mixin;

public enum InjectionKind
{
    Inject,
    Redirect,
    Overwrite,
    ModifyArgument,
    ModifyValue,
    ModifyConstant,
    WrapCall,
}
