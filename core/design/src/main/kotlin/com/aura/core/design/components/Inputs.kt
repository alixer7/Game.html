package com.aura.core.design.components

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.unit.dp
import com.aura.core.design.R
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.MaterialRoles

/** Single or multi-line text input on the theme's input material. */
@Composable
fun AuraTextField(
    value: String,
    onValueChange: (String) -> Unit,
    modifier: Modifier = Modifier,
    placeholder: String = "",
    leadingIcon: ImageVector? = null,
    trailing: (@Composable () -> Unit)? = null,
    singleLine: Boolean = true,
    minLines: Int = 1,
    maxLines: Int = if (singleLine) 1 else 6,
    keyboardType: KeyboardType = KeyboardType.Text,
    imeAction: ImeAction = ImeAction.Default,
    onImeAction: (() -> Unit)? = null,
    secret: Boolean = false,
    enabled: Boolean = true,
    focusRequester: FocusRequester? = null,
) {
    val theme = Aura.theme
    val c = theme.colors
    val style = theme.typography.body.copy(color = c.onSurface)
    BasicTextField(
        value = value,
        onValueChange = onValueChange,
        modifier = modifier.then(if (focusRequester != null) Modifier.focusRequester(focusRequester) else Modifier),
        enabled = enabled,
        singleLine = singleLine,
        minLines = minLines,
        maxLines = maxLines,
        textStyle = style,
        cursorBrush = SolidColor(c.primary),
        visualTransformation = if (secret) PasswordVisualTransformation() else VisualTransformation.None,
        keyboardOptions = KeyboardOptions(keyboardType = if (secret) KeyboardType.Password else keyboardType, imeAction = imeAction, autoCorrectEnabled = !secret),
        keyboardActions = KeyboardActions(onAny = { onImeAction?.invoke() }),
        decorationBox = { inner ->
            Row(
                Modifier.fillMaxWidth().heightIn(min = 52.dp).auraSurface(theme.material(MaterialRoles.INPUT), theme.chipShape).padding(horizontal = 16.dp, vertical = 12.dp),
                verticalAlignment = if (singleLine) Alignment.CenterVertically else Alignment.Top,
            ) {
                if (leadingIcon != null) { Icon(leadingIcon, null, Modifier.size(20.dp), tint = c.onSurfaceMuted); Spacer(Modifier.width(10.dp)) }
                Box(Modifier.weight(1f)) {
                    if (value.isEmpty() && placeholder.isNotEmpty()) Text(placeholder, style = style.copy(color = c.onSurfaceMuted), maxLines = maxLines)
                    inner()
                }
                if (trailing != null) { Spacer(Modifier.width(6.dp)); trailing() }
            }
        },
    )
}

/** Universal search field: search icon, clear button, search IME action. */
@Composable
fun AuraSearchBar(
    query: String,
    onQueryChange: (String) -> Unit,
    modifier: Modifier = Modifier,
    placeholder: String = stringResource(R.string.aura_search),
    onSearch: (() -> Unit)? = null,
    focusRequester: FocusRequester? = null,
    trailing: (@Composable () -> Unit)? = null,
) {
    AuraTextField(
        value = query, onValueChange = onQueryChange, modifier = modifier, placeholder = placeholder,
        leadingIcon = AuraIcons.Search, imeAction = ImeAction.Search, onImeAction = onSearch, focusRequester = focusRequester,
        trailing = {
            Row(verticalAlignment = Alignment.CenterVertically) {
                AnimatedVisibility(query.isNotEmpty(), enter = fadeIn(), exit = fadeOut()) {
                    AuraIconButton(AuraIcons.Close, stringResource(R.string.aura_clear), { onQueryChange("") }, size = 36.dp, iconSize = 18.dp, tint = Aura.colors.onSurfaceMuted)
                }
                trailing?.invoke()
            }
        },
    )
}
