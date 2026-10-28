module RippleComponent.Demo

open Feliz

/// Mounts a Fable.Ripple.Dom view into a div that this component owns. The view's scope, and with it
/// every worker it started, is disposed when the component unmounts.
[<ReactComponent>]
let RippleHost (view: unit -> Fable.Ripple.Dom.DomItem) =
    let id = React.useId ()

    React.useEffect ((fun () -> Fable.Ripple.Dom.Html.mount id view), [| box id |])

    Html.div [ prop.id id ]

[<ReactComponent>]
let RippleDemo () = RippleHost View.view
